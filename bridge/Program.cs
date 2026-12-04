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
    const string Version = "0.3.5 Exact Gain";
    static int presetChannel = 1;
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AM4-Control", "Bridge-ExactGain");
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

    // Latch removal until the owner releases this route, even if the same ID
    // returns between two presence checks.
    sealed class PortWatch : IDisposable
    {
        readonly DeviceWatcher watcher;
        readonly string first, second;
        public volatile bool Removed;
        public PortWatch(bool input, string first, string second)
        {
            this.first = first;
            this.second = second;
            watcher = DeviceInformation.CreateWatcher(input ? MidiInPort.GetDeviceSelector() : MidiOutPort.GetDeviceSelector());
            watcher.Added += Added;
            watcher.Updated += Updated;
            watcher.Removed += OnRemoved;
            watcher.Start();
        }
        void Added(DeviceWatcher sender, DeviceInformation device) { }
        void Updated(DeviceWatcher sender, DeviceInformationUpdate device) { }
        void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate device)
        {
            if (Matches(device.Id, first, second)) Removed = true;
        }
        public static bool Matches(string id, string first, string second)
        {
            return string.Equals(id, first, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(id, second, StringComparison.OrdinalIgnoreCase);
        }
        public void Dispose()
        {
            watcher.Removed -= OnRemoved;
            watcher.Added -= Added;
            watcher.Updated -= Updated;
            var status = watcher.Status;
            if (status == DeviceWatcherStatus.Started || status == DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
        }
    }

    // AM4-Edit repeats this discovery request while waiting for the device.
    // Idle sessions and ordinary parameter traffic are never timed out.
    sealed class Discovery
    {
        static readonly byte[] Request = {0xf0,0,1,0x74,0x7f,0,0x7a,0xf7};
        long first;
        int count;
        public void Observe(bool hardware, byte[] bytes, long now)
        {
            if (hardware && CompleteSysEx(bytes)) { count = 0; return; }
            if (!hardware && bytes.SequenceEqual(Request))
            {
                if (count == 0) first = now;
                if (count < 3) count++;
            }
        }
        public bool TimedOut(long now) { return count >= 3 && now - first >= 8000; }
    }

    // A generation owns all four handles. A failed generation never replays its traffic.
    sealed class Route : IDisposable
    {
        MidiInPort hardwareIn, editorIn, codeIn;
        IMidiOutPort codeOut;
        Gain gain;
        DirectDial direct;
        readonly Dictionary<int,Gain> ampControls = new();
        IMidiOutPort hardwareOut, editorOut;
        readonly object gate = new object();
        readonly Capture capture;
        bool active;
        PortWatch inputs, outputs;
        readonly Discovery discovery = new Discovery();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public string ReconnectReason()
        {
            lock (gate)
            {
                if (Broken) return "MIDI send failed";
                if (inputs.Removed || outputs.Removed) return "selected MIDI port removed";
                if (discovery.TimedOut(clock.ElapsedMilliseconds)) return "editor discovery received no hardware reply";
                return null;
            }
        }
        public volatile bool Broken;
        public Route(Capture capture) { this.capture = capture; }

        public async Task Open(string[] ids, bool deck)
        {
            inputs = new PortWatch(true, ids[0], ids[2]);
            outputs = new PortWatch(false, ids[1], ids[3]);
            hardwareOut = await MidiOutPort.FromIdAsync(ids[1]);
            editorOut = await MidiOutPort.FromIdAsync(ids[3]);
            hardwareIn = await MidiInPort.FromIdAsync(ids[0]);
            editorIn = await MidiInPort.FromIdAsync(ids[2]);
            if (hardwareIn == null || editorIn == null || hardwareOut == null || editorOut == null)
                throw new IOException("A port is missing or busy.");
            if (ids.Length == 6)
            {
                codeIn = await MidiInPort.FromIdAsync(ids[4]);
                codeOut = await MidiOutPort.FromIdAsync(ids[5]);
                if (codeIn == null || codeOut == null) throw new IOException("Code 2 port unavailable.");
                gain = new Gain(b => hardwareOut.SendBuffer(b.AsBuffer()), b => codeOut.SendBuffer(b.AsBuffer()));
            }

            if (deck && gain == null) gain = new Gain(b => hardwareOut.SendBuffer(b.AsBuffer()), _ => {});
            if (deck)
            {
                direct = new DirectDial(f => { hardwareOut.SendBuffer(f.AsBuffer()); capture.Event("VP>HW "+BitConverter.ToString(f).Replace('-',' ')); });
                foreach (int address in new int[]{0,11,12,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145})
                    ampControls[address] = address == 11 ? gain : new Gain(b => hardwareOut.SendBuffer(b.AsBuffer()), _ => {}, address);
            }
            lock (gate)
            {
                if (codeIn != null) codeIn.MessageReceived += FromCode;
                hardwareIn.MessageReceived += FromHardware;
                editorIn.MessageReceived += FromEditor;
                active = true;
            }
        }
        public string DialCommand(string line)
        {
            lock(gate)
            {
                if (!active || Broken) return "DIRECT OFFLINE";
                try {
                    if (line.StartsWith("PRESET ", StringComparison.Ordinal)) {
                        if (!int.TryParse(line.Substring(7), out int pc) || pc < 0 || pc > 103) return "PRESET ERROR";
                        hardwareOut.SendMessage(new MidiProgramChangeMessage((byte)(presetChannel-1), (byte)pc));
                        capture.Event($"VP>HW {0xC0+presetChannel-1:X2} {pc:X2}");
                        return "PRESET SENT";
                    }
                    if (line.StartsWith("SETGAIN ", StringComparison.Ordinal)) {
                        if (!int.TryParse(line.AsSpan(8), System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out int target) || target > 1000)
                            return "SETGAIN ERROR";
                        gain.SetAbsolute(target,clock.ElapsedMilliseconds);
                        return "SETGAIN " + target;
                    }
                    return direct.Command(line,clock.ElapsedMilliseconds);
                }
                catch(Exception ex) { Broken=true; capture.Event(ex.Message); return "DIRECT OFFLINE"; }
            }
        }
        public int? DeckInput(int address, int ticks)
        {
            lock (gate)
            {
                if (!active || Broken) return null;
                try { return ampControls.TryGetValue(address, out var control) ? control.DeckInput(ticks, clock.ElapsedMilliseconds) : null; }
                catch (Exception ex) { Broken = true; Console.Error.WriteLine(ex.Message); return null; }
            }
        }
        void FromCode(MidiInPort source, MidiMessageReceivedEventArgs e)
        {
            lock (gate)
            {
                if (!active || Broken) return;
                try { gain.Turn(e.Message.RawData.ToArray(), clock.ElapsedMilliseconds); }
                catch (Exception ex) { Broken=true; Console.Error.WriteLine(ex.Message); }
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
                    var bytes = data.ToArray();
                    if (direct != null && direct.Observe(hardware,bytes,clock.ElapsedMilliseconds)) return;
                    if (gain != null && gain.Observe(hardware,bytes,clock.ElapsedMilliseconds)) return;
                    if (bytes.Length >= 18 && ampControls.TryGetValue(bytes[8] + (bytes[9] << 7), out var control)
                        && control != gain && control.Observe(hardware, bytes, clock.ElapsedMilliseconds)) return;
                    (hardware ? editorOut : hardwareOut).SendBuffer(data);
                    discovery.Observe(hardware, bytes, clock.ElapsedMilliseconds);
                    capture.Packet(hardware, bytes);
                }
                catch (Exception ex) { Broken = true; Console.Error.WriteLine("Route failure: " + ex.Message); }
            }
        }
        public void Dispose()
        {
            lock (gate) { active = false; }
            if (codeIn != null) { codeIn.MessageReceived -= FromCode; codeIn.Dispose(); }
            if (codeOut != null) codeOut.Dispose();
            if (inputs != null) inputs.Dispose();
            if (outputs != null) outputs.Dispose();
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
        return ids.Where((id,index) => index%2 == 0).All(id => ins.Any(p => p.Id == id))
            && ids.Where((id,index) => index%2 == 1).All(id => outs.Any(p => p.Id == id));
    }
    static async Task Run(string[] ids, Capture capture, bool deck)
    {
        string previousError = "";
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                using (var route = new Route(capture))
                {
                    if (!await Present(ids)) throw new IOException("Waiting for saved MIDI ports to return.");
                    await route.Open(ids, deck);
                    using var pipeStop = CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
                    Task pipe = deck ? DeckPipe.Serve(route.DeckInput,route.DialCommand, pipeStop.Token) : Task.CompletedTask;
                    try
                    {
                    previousError = "";
                    Console.WriteLine("Connected. Open AM4-Edit on side A. Ctrl+C to finish.");
                    capture.Event("CONNECTED");
                    int ticks = 0;
                    string reason;
                    do
                    {
                        await Task.Delay(1500, Stop.Token);
                        if (deck && pipe.IsCompleted) await pipe;
                        if (++ticks % 4 == 0) Console.WriteLine(capture.Summary());
                        reason = route.ReconnectReason();
                        if (reason == null && !await Present(ids)) reason = "selected MIDI port unavailable";
                    } while (reason == null);
                    Console.WriteLine("Reconnecting: " + reason);
                    capture.Event("DISCONNECTED " + reason);
                    }
                    finally
                    {
                        pipeStop.Cancel();
                        try { await pipe; } catch (OperationCanceledException) when (pipeStop.IsCancellationRequested) {}
                    }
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
            Gain.Test();
            DirectDial.Test();
            var probe = new byte[]{0xf0,0,1,0x74,0x7f,0,0x7a,0xf7};
            var discovery = new Discovery();
            if (discovery.TimedOut(20000)) throw new Exception("Idle route timed out");
            foreach (var time in new long[]{100,200,300}) discovery.Observe(false, probe, time);
            if (discovery.TimedOut(8099) || !discovery.TimedOut(8100)) throw new Exception("Discovery timeout regression");
            discovery.Observe(true, new byte[]{0xf0,0xf7}, 9000);
            if (discovery.TimedOut(20000)) throw new Exception("Reply failed to clear timeout");
            if (!PortWatch.Matches("a","A","B") || PortWatch.Matches("C","A","B")) throw new Exception("Port matching regression");
            using (var capture = new Capture(Path.GetTempFileName()))
            {
                capture.Packet(false, new byte[]{0xf0,0xf7});
                capture.Packet(true, new byte[]{0xf0,1});
                if (capture.Summary() != "EDIT>HW 1 (1 complete SysEx), HW>EDIT 1 (0 complete SysEx), missing log entries 0")
                    throw new Exception("Counter regression");
            }
            return 0;
        }
        int channelArg = Array.IndexOf(args, "--midi-channel");
        if (channelArg >= 0 && (channelArg+1 >= args.Length || !int.TryParse(args[channelArg+1], out presetChannel) || presetChannel < 1 || presetChannel > 16))
            throw new ArgumentException("--midi-channel requires a number from 1 through 16.");
        Console.WriteLine("AM4 Bridge " + Version);
        Directory.CreateDirectory(Folder);
        var original = Path.Combine(Path.GetDirectoryName(Folder), "Bridge", "ports.txt");
        if (!File.Exists(Config) && File.Exists(original)) File.Copy(original, Config);
        var ids = !args.Contains("--setup") && File.Exists(Config) ? File.ReadAllLines(Config) : await Setup();
        if (ids.Length != 4 || ids.Any(string.IsNullOrWhiteSpace) || ids[0] == ids[2] || ids[1] == ids[3])
            throw new IOException("Invalid saved ports. Run with --setup.");
        if (args.Contains("--code2"))
        {
            string input = Pick("Code 2 encoder INPUT", await Ports(true), "Code 1");
            string output = Pick("Code 2 LED OUTPUT", await Ports(false), "Code 1");
            if (ids.Contains(input) || ids.Contains(output) || new[]{input,output}.Any(id => id.IndexOf("MIDIU_LOOP_",StringComparison.OrdinalIgnoreCase)>=0))
                throw new IOException("Select the Code 2 USB ports for the encoder and LED.");
            ids = ids.Concat(new[]{input, output}).ToArray();
            Console.WriteLine("Code 2 Gain test active: CH1 CC4 relative input, CC72 ring feedback.");
        }
        var path = Path.Combine(Folder, "bridge-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".log");
        Console.WriteLine("Session log: " + path);
        using (var capture = new Capture(path))
        {
            capture.Event("VERSION " + Version + " Windows " + Environment.OSVersion.Version + " UBR " +
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", "?"));
            foreach (var id in ids) capture.Event("PORT " + id);
            Console.CancelKeyPress += (s,e) => { e.Cancel = true; Stop.Cancel(); };
            try { await Run(ids, capture, args.Contains("--streamdeck")); } catch (OperationCanceledException) { if (!Stop.IsCancellationRequested) throw; }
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
