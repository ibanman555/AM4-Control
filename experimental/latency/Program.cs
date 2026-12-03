using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Windows.Devices.Enumeration;
using Windows.Devices.Midi;

internal static class Program
{
    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);

    static string Gain(string caption)
    {
        if (caption==null || !caption.StartsWith("Gain:",StringComparison.OrdinalIgnoreCase)) return null;
        string field=caption.Substring(5).Split(new[]{", Modifier"},StringSplitOptions.None)[0].Trim();
        return decimal.TryParse(field.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)
            ? n.ToString("0.00",CultureInfo.InvariantCulture) : null;
    }

    static AutomationElement Locate(IntPtr handle)
    {
        var sliders=AutomationElement.FromHandle(handle).FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Slider));
        var matches=sliders.Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen && Gain(e.Current.Name)!=null).ToList();
        if(matches.Count!=1) throw new InvalidOperationException("Select Amp in FX Edit and show exactly one visible Gain knob.");
        return matches[0];
    }

    static int Main(string[] args)
    {
        try { return Run(args).GetAwaiter().GetResult(); }
        catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
    }

    static async Task<int> Run(string[] args)
    {
        if(args.SequenceEqual(new[]{"--self-test"}))
        {
            if(Gain("Gain: 4.96, Modifier Disabled")!="4.96" || Gain("Gain: 0,00")!="0.00" || Gain("Input Gain: 1")!=null)
                throw new Exception("Caption regression");
            using (new CacheRequest().Activate())
            {
                var desktop=AutomationElement.FromHandle(GetDesktopWindow());
                _=desktop.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Slider)).Count;
            }
            Console.WriteLine("UI Automation startup and Gain caption tests passed.");
            return 0;
        }
        if(args.Length!=1 || (args[0]!="direct" && args[0]!="loopback"))
            throw new ArgumentException("Run AM4-Latency-Probe.exe direct or AM4-Latency-Probe.exe loopback.");

        var names=new[]{"AM4-Edit","AM4 Edit","AM4-Editor","AM4-Edit-x64"};
        var editor=names.SelectMany(Process.GetProcessesByName).SingleOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero)
            ?? throw new Exception("Open AM4-Edit and select the Amp Gain panel.");
        var element=Locate(editor.MainWindowHandle);
        var devices=await DeviceInformation.FindAllAsync(MidiInPort.GetDeviceSelector());
        var exact=devices.Where(d=>d.Name.Equals("AM4 MIDI In",StringComparison.OrdinalIgnoreCase)).ToArray();
        DeviceInformation selected;
        if(exact.Length==1) selected=exact[0];
        else
        {
            for(int i=0;i<devices.Count;i++) Console.WriteLine($"{i+1}. {devices[i].Name}");
            Console.Write("Physical AM4 MIDI input number: ");
            if(!int.TryParse(Console.ReadLine(),out int iPort) || iPort<1 || iPort>devices.Count) throw new Exception("Invalid selection");
            selected=devices[iPort-1];
        }
        using var input=await MidiInPort.FromIdAsync(selected.Id) ?? throw new IOException("Could not open shared physical AM4 MIDI input.");
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AM4-Control","Experimental","Latency");
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,$"{args[0]}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.tsv");
        using var sink=File.CreateText(path);
        using var events=new BlockingCollection<string>(16384);
        var clock=Stopwatch.StartNew();
        int lost=0;
        void Log(string kind,string data) {
            string row=FormattableString.Invariant($"{clock.Elapsed.TotalMilliseconds:F3}\t{kind}\t{data}");
            if(!events.TryAdd(row)) Interlocked.Increment(ref lost);
        }
        var writer=Task.Run(()=>{ foreach(var row in events.GetConsumingEnumerable()) sink.WriteLine(row); });
        var gate=new object(); bool live=true;
        void Midi(MidiInPort port,MidiMessageReceivedEventArgs e) {
            lock(gate) if(live) Log("RX",Convert.ToHexString(e.Message.RawData.ToArray()));
        }
        using var stop=new CancellationTokenSource();
        ConsoleCancelEventHandler cancel=(_,e)=>{e.Cancel=true;stop.Cancel();};
        Console.CancelKeyPress+=cancel;
        Log("START",$"{args[0]} {DateTime.UtcNow:O} {selected.Name}");
        Console.WriteLine($"Recording {selected.Name} and Edit Gain. File: {path}");
        try
        {
            input.MessageReceived+=Midi;
            foreach(string phase in new[]{"HARDWARE","VP"})
            {
                Console.WriteLine($"Next: {phase}. Press Enter, then turn Gain on {phase} for five seconds. Stop and leave it idle until this phase ends.");
                if(Console.ReadLine()==null || stop.IsCancellationRequested) break;
                Log("PHASE",phase);
                long until=clock.ElapsedMilliseconds+12000;
                uint? lastPid=null;
                while(clock.ElapsedMilliseconds<until && !stop.IsCancellationRequested)
                {
                    long start=clock.ElapsedTicks;
                    // A cached element avoids traversing the editor's UI tree on every sample.
                    string value=Gain(element.Current.Name);
                    if(value==null) throw new Exception("Gain control changed. Repeat on the same Amp panel.");
                    Log("EDIT",value+"\t"+Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("F3",CultureInfo.InvariantCulture));
                    GetWindowThreadProcessId(GetForegroundWindow(),out uint pid);
                    if(pid!=lastPid) { Log("FOCUS",pid==editor.Id?"Edit":"Other"); lastPid=pid; }
                    await Task.Delay(50);
                }
                Log("END",phase);
                if(stop.IsCancellationRequested) break;
            }
        }
        finally
        {
            lock(gate) live=false;
            input.MessageReceived-=Midi;
            Console.CancelKeyPress-=cancel;
            Log("DROPPED",lost.ToString());
            events.CompleteAdding(); await writer; sink.Flush();
            Console.WriteLine("Saved: "+path);
        }
        return 0;
    }
}
