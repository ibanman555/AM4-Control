using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Devices.Midi;
using Microsoft.Win32;

internal static class Program
{
    const string Version = "0.1.0";
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AM4-Control", "Bridge");
    static readonly string Config = Path.Combine(Folder, "ports.txt");
    static readonly CancellationTokenSource Stop = new CancellationTokenSource();

    static async Task<DeviceInformation[]> Ports(bool input)
    {
        var selector = input ? MidiInPort.GetDeviceSelector() : MidiOutPort.GetDeviceSelector();
        return (await DeviceInformation.FindAllAsync(selector)).OrderBy(d => d.Name).ThenBy(d => d.Id).ToArray();
    }

    static string Pick(string role, DeviceInformation[] choices, string suggestion)
    {
        Console.WriteLine("\n" + role);
        for (int i = 0; i < choices.Length; i++)
            Console.WriteLine("{0,3}  {1}  {2}", i + 1, choices[i].Name, choices[i].Id);
        if (choices.Length == 0) throw new InvalidOperationException("Windows exposed no ports for " + role);
        var matches = choices.Where(d => d.Name.Equals(suggestion, StringComparison.OrdinalIgnoreCase)).ToArray();
        while (true)
        {
            Console.Write(matches.Length == 1 ? "Number [Enter for " + suggestion + "]: " : "Number: ");
            string line = Console.ReadLine();
            if (line == null) throw new OperationCanceledException();
            if (line == "" && matches.Length == 1) return matches[0].Id;
            int n;
            if (int.TryParse(line, out n) && n > 0 && n <= choices.Length) return choices[n-1].Id;
        }
    }

    static async Task<string[]> Setup()
    {
        var inputs = await Ports(true);
        var outputs = await Ports(false);
        var ids = new[] { Pick("FROM hardware (physical AM4 input)", inputs, "AM4 MIDI In"),
            Pick("TO hardware (physical AM4 output)", outputs, "AM4 MIDI Out"),
            Pick("FROM editor (bridge side B input)", inputs, "AM4 Control (B)"),
            Pick("TO editor (bridge side B output)", outputs, "AM4 Control (B)") };
        if (ids[0] == ids[2] || ids[1] == ids[3])
            throw new InvalidOperationException("Hardware and editor must use distinct ports.");
        File.WriteAllLines(Config, ids);
        return ids;
    }

    // A generation owns all four handles. A failed generation never replays its traffic.
    sealed class Route : IDisposable
    {
        MidiInPort hardwareIn, editorIn;
        IMidiOutPort hardwareOut, editorOut;
        readonly object gate = new object();
        readonly Capture capture;
        bool active;
        public volatile bool Broken;
        public Route(Capture capture) { this.capture = capture; }

        public async Task Open(string[] ids)
        {
            hardwareOut = await MidiOutPort.FromIdAsync(ids[1]);
            editorOut = await MidiOutPort.FromIdAsync(ids[3]);
            hardwareIn = await MidiInPort.FromIdAsync(ids[0]);
            editorIn = await MidiInPort.FromIdAsync(ids[2]);
            if (hardwareIn == null || editorIn == null || hardwareOut == null || editorOut == null)
                throw new IOException("A port is missing or busy.");
            lock (gate)
            {
                hardwareIn.MessageReceived += FromHardware;
                editorIn.MessageReceived += FromEditor;
                active = true;
            }
        }
        void FromHardware(MidiInPort source, MidiMessageReceivedEventArgs e) { Forward(true, e); }
        void FromEditor(MidiInPort source, MidiMessageReceivedEventArgs e) { Forward(false, e); }
        void Forward(bool hardware, MidiMessageReceivedEventArgs e)
        {
            lock (gate)
            {
                if (!active || Broken) return;
                try
                {
                    var data = e.Message.RawData;
                    (hardware ? editorOut : hardwareOut).SendBuffer(data);
                    capture.Packet(hardware, data.ToArray());
                }
                catch (Exception ex) { Broken = true; Console.Error.WriteLine("Route failure: " + ex.Message); }
            }
        }
        public void Dispose()
        {
            lock (gate) { active = false; }
            if (hardwareIn != null) { hardwareIn.MessageReceived -= FromHardware; hardwareIn.Dispose(); }
            if (editorIn != null) { editorIn.MessageReceived -= FromEditor; editorIn.Dispose(); }
            if (hardwareOut != null) hardwareOut.Dispose();
            if (editorOut != null) editorOut.Dispose();
        }
    }

    sealed class Capture : IDisposable
    {
        readonly BlockingCollection<string> queue = new BlockingCollection<string>(4096);
        readonly Task writer;
        long hw, ed, hwSysEx, edSysEx, lost;
        public Capture(string path)
        {
            var file = File.CreateText(path);
            writer = Task.Run(() => {
                using (file)
                {
                    foreach (var line in queue.GetConsumingEnumerable()) file.WriteLine(line);
                }
            });
        }
        public void Event(string message)
        {
            if (!queue.TryAdd(DateTime.UtcNow.ToString("O") + " " + message)) Interlocked.Increment(ref lost);
        }
        public void Packet(bool hardware, byte[] data)
        {
            bool sysex = CompleteSysEx(data);
            if (hardware) { Interlocked.Increment(ref hw); if (sysex) Interlocked.Increment(ref hwSysEx); }
            else { Interlocked.Increment(ref ed); if (sysex) Interlocked.Increment(ref edSysEx); }
            Event((hardware ? "HW>EDIT " : "EDIT>HW ") + BitConverter.ToString(data).Replace('-', ' '));
        }
        public string Summary()
        {
            return string.Format("EDIT>HW {0} ({1} complete SysEx), HW>EDIT {2} ({3} complete SysEx), missing log entries {4}",
                Interlocked.Read(ref ed), Interlocked.Read(ref edSysEx), Interlocked.Read(ref hw),
                Interlocked.Read(ref hwSysEx), Interlocked.Read(ref lost));
        }
        public void Dispose() { queue.CompleteAdding(); writer.GetAwaiter().GetResult(); queue.Dispose(); }
    }

    static bool CompleteSysEx(byte[] d) { return d.Length >= 2 && d[0] == 0xf0 && d[d.Length-1] == 0xf7; }
    static async Task<bool> Present(string[] ids)
    {
        var ins = await Ports(true);
        var outs = await Ports(false);
        return new[] {ids[0], ids[2]}.All(id => ins.Any(p => p.Id == id))
            && new[] {ids[1], ids[3]}.All(id => outs.Any(p => p.Id == id));
    }
    static async Task Run(string[] ids, Capture capture)
    {
        string previousError = "";
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                using (var route = new Route(capture))
                {
                    await route.Open(ids);
                    previousError = "";
                    Console.WriteLine("Connected. Open AM4-Edit on side A. Ctrl+C to finish.");
                    capture.Event("CONNECTED");
                    int ticks = 0;
                    do
                    {
                        await Task.Delay(1500, Stop.Token);
                        if (++ticks % 4 == 0) Console.WriteLine(capture.Summary());
                    } while (!route.Broken && await Present(ids));
                    capture.Event("DISCONNECTED");
                }
            }
            catch (Exception ex)
            {
                if (Stop.IsCancellationRequested) throw new OperationCanceledException();
                if (previousError != ex.Message) { Console.WriteLine("Waiting: " + ex.Message); capture.Event("WAIT " + ex.Message); }
                previousError = ex.Message;
            }
            await Task.Delay(1500, Stop.Token);
        }
    }

    static async Task<int> Start(string[] args)
    {
        if (args.Contains("--self-test"))
        {
            using (var capture = new Capture(Path.GetTempFileName()))
            {
                capture.Packet(false, new byte[]{0xf0,0xf7});
                capture.Packet(true, new byte[]{0xf0,1});
                if (capture.Summary() != "EDIT>HW 1 (1 complete SysEx), HW>EDIT 1 (0 complete SysEx), missing log entries 0")
                    throw new Exception("Counter regression");
            }
            return 0;
        }
        Console.WriteLine("AM4 Bridge " + Version);
        Directory.CreateDirectory(Folder);
        var ids = !args.Contains("--setup") && File.Exists(Config) ? File.ReadAllLines(Config) : await Setup();
        if (ids.Length != 4 || ids.Any(string.IsNullOrWhiteSpace) || ids[0] == ids[2] || ids[1] == ids[3])
            throw new IOException("Invalid saved ports. Run with --setup.");
        var path = Path.Combine(Folder, "bridge-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".log");
        Console.WriteLine("Session log: " + path);
        using (var capture = new Capture(path))
        {
            capture.Event("VERSION " + Version + " Windows " + Environment.OSVersion.Version + " UBR " +
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", "?"));
            foreach (var id in ids) capture.Event("PORT " + id);
            Console.CancelKeyPress += (s,e) => { e.Cancel = true; Stop.Cancel(); };
            try { await Run(ids, capture); } catch (OperationCanceledException) { if (!Stop.IsCancellationRequested) throw; }
            capture.Event(capture.Summary());
            Console.WriteLine(capture.Summary());
        }
        return 0;
    }
    static int Main(string[] args)
    {
        try { return Start(args).GetAwaiter().GetResult(); }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
