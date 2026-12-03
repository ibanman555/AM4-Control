using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Midi;

internal static class DirectEntry
{
    static async Task<int> Main(string[] args)
    {
        try { return await Program.DirectMain(args); }
        catch (OperationCanceledException) { return 0; }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}

internal static partial class Program
{
    internal static async Task<int> DirectMain(string[] args)
    {
        if (args.SequenceEqual(new[]{"--self-test"})) { SharedGain.Test(); DirectDial.Test(); FullControls.Test(); return 0; }
        int channelIndex=Array.IndexOf(args,"--midi-channel");
        if (channelIndex>=0)
        {
            if (channelIndex+1>=args.Length || !int.TryParse(args[channelIndex+1],out presetChannel) || presetChannel<1 || presetChannel>16)
                throw new ArgumentException("--midi-channel requires 1 through 16.");
            args=args.Take(channelIndex).Concat(args.Skip(channelIndex+2)).ToArray();
        }
        if (!args.Contains("--direct") || !args.Contains("--streamdeck") ||
            args.Except(new[]{"--direct","--streamdeck","--setup"}).Any())
            throw new ArgumentException("Run AM4-Bridge-Direct-Full.exe --streamdeck --direct (optional --setup).");
        if (Process.GetProcessesByName("AM4-Bridge").Length != 0 || Process.GetProcessesByName("AM4-Bridge-Direct-Gain").Length != 0)
            throw new IOException("Close the running Bridge with Ctrl+C before sharing its plugin pipe.");
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AM4-Control","Experimental","Direct-Full");
        Directory.CreateDirectory(folder);
        using var instance = new FileStream(Path.Combine(folder,"instance.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        string config = Path.Combine(folder,"ports.txt");
        string[] ids;
        if (!File.Exists(config) || args.Contains("--setup"))
        {
            ids = new[]{Pick("Physical AM4 input",await Ports(true),"AM4 MIDI In"),
                        Pick("Physical AM4 output",await Ports(false),"AM4 MIDI Out")};
            File.WriteAllLines(config + ".tmp",ids);
            File.Move(config + ".tmp",config,true);
        }
        else ids = File.ReadAllLines(config);
        if (ids.Length!=2 || ids.Any(string.IsNullOrWhiteSpace)) throw new IOException("Invalid direct ports. Add --setup.");
        string path = Path.Combine(folder,"full-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".log");
        Console.WriteLine("Full-plugin direct test. Session log: " + path);
        using var capture = new Capture(path);
        foreach (string id in ids) capture.Event("PORT " + id);
        Console.CancelKeyPress += (s,e) => { e.Cancel=true; Stop.Cancel(); };
        string lastError=null;
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                await SharedSession(ids,capture);
                lastError=null;
            }
            catch (Exception ex) when (!Stop.IsCancellationRequested)
            {
                if (lastError!=ex.Message) Console.WriteLine("Waiting: " + ex.Message);
                lastError=ex.Message;
                capture.Event("RECONNECT " + ex.Message);
            }
            await Task.Delay(1500,Stop.Token);
        }
        return 0;
    }

    static async Task SharedSession(string[] ids,Capture capture)
    {
        using var inputs=new PortWatch(true,ids[0],ids[0]);
        using var outputs=new PortWatch(false,ids[1],ids[1]);
        using var input=await MidiInPort.FromIdAsync(ids[0]) ?? throw new IOException("Physical AM4 input unavailable");
        using var output=await MidiOutPort.FromIdAsync(ids[1]) ?? throw new IOException("Physical AM4 output unavailable");
        var gate=new object();
        bool active=true;
        var controls=new FullControls(bytes => {
            capture.Event("TX " + Convert.ToHexString(bytes));
            output.SendBuffer(bytes.AsBuffer());
        },capture.Event,presetChannel);
        void Receive(MidiInPort sender,MidiMessageReceivedEventArgs e)
        {
            lock (gate) { if (active) controls.Observe(e.Message.RawData.ToArray(),Environment.TickCount64); }
        }
        int? Adjust(int address,int ticks)
        {
            lock (gate) { return active ? controls.Input(address,ticks,Environment.TickCount64) : null; }
        }
        string Command(string line)
        {
            lock (gate) { return active ? controls.Command(line,Environment.TickCount64) : "DIRECT OFFLINE"; }
        }
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        input.MessageReceived+=Receive;
        Task pipe=DeckPipe.Serve(Adjust,Command,cancel.Token);
        Task display=DeckPipe.Serve(Adjust,_=>"DIRECT UNAVAILABLE",cancel.Token,"AM4-Control-Experimental-Display-v1");
        try
        {
            capture.Event("CONNECTED");
            Console.WriteLine("Physical AM4 ports open. Open AM4 Control on the Deck. Ctrl+C to finish.");
            while (!inputs.Removed && !outputs.Removed && await Present(ids))
            {
                var delay=Task.Delay(1500,Stop.Token);
                Task finished=await Task.WhenAny(pipe,display,delay);
                if (finished!=delay) { await finished; break; }
                await delay;
            }
        }
        finally
        {
            lock (gate) active=false;
            input.MessageReceived-=Receive;
            cancel.Cancel();
            try { await Task.WhenAll(pipe,display); } catch (OperationCanceledException) when (cancel.IsCancellationRequested) {}
            capture.Event("DISCONNECTED");
        }
    }
}
