using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using Windows.Devices.Enumeration;
using Windows.Devices.Midi;

internal sealed class Engine
{
    readonly CancellationTokenSource stop=new();
    readonly object gate=new();
    readonly TraceLog log;
    readonly bool fixture;
    int generation;
    long lastId,rx;
    Action<byte[]> output;
    Func<bool> lost;
    volatile bool failed;
    readonly ManualResetEventSlim finished=new();
    Engine(TraceLog l,bool test){log=l;fixture=test;}
    static void Say(string s) { try { Console.WriteLine(s); } catch(IOException){ Environment.Exit(3); } }
    void Shutdown(string reason)
    {
        if(stop.IsCancellationRequested)return;
        log.Log("shutdown",reason);
        new Thread(()=>{if(!finished.Wait(1500))Environment.Exit(4);}){IsBackground=true}.Start();
        stop.Cancel();
    }
    void Attach(Action<byte[]> send,Func<bool> removed)
    {
        lock(gate){
            output=send; lost=removed; failed=false; generation++;
            log.Log(generation==1?"usb_connected":"usb_reconnected",new{generation});
            Say("ONLINE "+generation);
        }
    }
    void Detach()
    {
        lock(gate){
            if(output==null)return;
            output=null;lost=null;
            log.Log("usb_disconnected",new{generation});
            Say("OFFLINE "+generation);
        }
    }
    void Received(byte[] bytes,int epoch,long arrival,long? portTicks)
    {
        long index=Interlocked.Increment(ref rx);
        var frame=Wire.Decode(bytes);
        if(log.Active)log.Log("rx",new{index,epoch,arrival,portTicks,hex=Convert.ToHexString(bytes),frame});
        if(frame!=null) {
            // Forward just the timing markers for the client's optional wait.
            // Neither the MIDI callback nor the transmit worker sleeps.
            if (RefreshMarker(frame))
                Say($"MARK {epoch} {index} {frame.block} {frame.address} {(long)Stopwatch.GetElapsedTime(0,arrival).TotalMicroseconds}");
            if(frame.address<1024 && Wire.Blocks.Contains(frame.block))
                Say($"RX {epoch} {index} "+JsonSerializer.Serialize(frame));
        } else if(bytes.Length==2 && bytes[0]==0xC0) Say($"RESET {epoch}");
        else if(bytes.Length>=6 && bytes[0]==240 && bytes[4]==21 && bytes[5]==1 && !Wire.Frame(bytes))
            log.Log("rejected_frame",new{index,epoch});
    }
    internal static bool RefreshMarker(Wire.Display f) => f?.action == 13 &&
        ((f.address == 2022 && f.block is 2 or 206 or 62 or 1) || (f.block == 206 && f.address == 63));
    void ProcessLine(string line)
    {
        if(fixture && line=="UNPLUG"){Detach();return;}
        if(fixture && line=="REPLUG"){Attach(b=>Say("TEST "+Convert.ToHexString(b)),()=>false);return;}
        var a=line.Split(' ',4);
        if(a.Length!=4 || !long.TryParse(a[0],out var id) || !int.TryParse(a[1],out var epoch) || !long.TryParse(a[2],out var deadline)){
            log.Log("rejected_message","format");Say("REJECT format");return;
        }
        var command=a[3];
        log.Log("command",new{id,epoch,command});
        string status;
        int count=0;
        lock(gate){
            bool expired()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>deadline;
            if(id<=lastId)status="duplicate";
            else{
                lastId=id;
                if(output==null || failed || epoch!=generation || lost() || stop.IsCancellationRequested)status="offline";
                else if(expired() || deadline-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>250)status="expired";
                else try{
                    status=Wire.Run(command,b=>{
                        if(stop.IsCancellationRequested || expired() || lost())throw new OperationCanceledException();
                        long start=Stopwatch.GetTimestamp();
                        output(b);
                        count++;
                        if(log.Active)log.Log("tx",new{id,epoch,count,start,end=Stopwatch.GetTimestamp(),hex=Convert.ToHexString(b)});
                    })?"sent":"invalid";
                } catch(OperationCanceledException){status="expired";}
                  catch(Exception e){status="send_failed";failed=true;log.Log("usb_error",e.Message);}
            }
        }
        log.Log(status=="sent"?"reply":"rejected_command",new{id,epoch,status,count});
        Say($"REPLY {id} {epoch} {status} {count}");
    }
    void Read()
    {
        try{
            string line;
            while(!stop.IsCancellationRequested && (line=Console.ReadLine())!=null){
                if(line=="STOP")break;
                ProcessLine(line);
            }
        } catch(Exception e){log.Log("stdin_error",e.Message);}
        finally {Shutdown("stdin ended");}
    }
    // Same Windows.Devices.Midi interface as the confirmed SD+ transport.
    // Require unambiguous physical friendly names; never fall back by index.
    internal static string Unique(IEnumerable<(string name,string id)> ports,string name)
    {
        var found=ports.Where(p=>string.Equals(p.name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
        return found.Length==1?found[0].id:null;
    }
    static async Task<string> Find(bool input)
    {
        var all=await DeviceInformation.FindAllAsync(input?MidiInPort.GetDeviceSelector():MidiOutPort.GetDeviceSelector());
        return Unique(all.Select(x=>(x.Name,x.Id)),input?"AM4 MIDI In":"AM4 MIDI Out");
    }
    static bool Router()
    {
        foreach(string name in new[]{"AM4-Bridge-SDPlus","AM4-Bridge","AM4-Bridge-Direct-Full","AM4-Bridge-Direct-Gain"}){
            var list=Process.GetProcessesByName(name);
            foreach(var p in list)p.Dispose();
            if(list.Length>0)return true;
        }
        return false;
    }
    async Task Session()
    {
        if(Router()) throw new IOException("Standalone Bridge detected");
        string i=await Find(true),o=await Find(false);
        if(i==null || o==null)throw new IOException("Missing or ambiguous AM4 MIDI In/Out");
        using var ins=new PortWatch(true,i,i);
        using var outs=new PortWatch(false,o,o);
        using var input=await MidiInPort.FromIdAsync(i) ?? throw new IOException("Input unavailable");
        using var port=await MidiOutPort.FromIdAsync(o) ?? throw new IOException("Output unavailable");
        bool Removed()=>ins.Removed || outs.Removed;
        stop.Token.ThrowIfCancellationRequested();
        int epoch=generation+1;
        void Receive(MidiInPort _,MidiMessageReceivedEventArgs args){
            try{
                long arrival=Stopwatch.GetTimestamp();
                var message=args.Message;
                long? portTicks=null;
                if(log.Active){try{portTicks=message.Timestamp.Ticks;}catch{}}
                Received(message.RawData.ToArray(),epoch,arrival,portTicks);
            }
            catch(Exception e){log.Log("rx_error",e.Message);}
        }
        input.MessageReceived+=Receive;
        try{
            if(Removed())return;
            Attach(b=>port.SendBuffer(b.AsBuffer()),Removed);
            int pass=0;
            while(!Removed() && !failed){
                await Task.Delay(100,stop.Token);
                if(++pass%15==0 && (Router() || i!=await Find(true) || o!=await Find(false)))break;
            }
        } finally { Detach(); input.MessageReceived-=Receive; }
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

    async Task Run(Process parent)
    {
        // Wait on a handle to this parent, never poll or kill a reused PID.
        new Thread(()=>{parent.WaitForExit();Shutdown("owner exited");}){IsBackground=true}.Start();
        if(fixture)Attach(b=>Say("TEST "+Convert.ToHexString(b)),()=>false);
        new Thread(Read){IsBackground=true}.Start();
        string previous=null;
        try{
            while(!stop.IsCancellationRequested){
                if(fixture){await Task.Delay(-1,stop.Token);break;}
                try{await Session();previous=null;}
                catch(Exception e) when(!stop.IsCancellationRequested){
                    if(previous!=e.Message){
                        log.Log("waiting",e.Message);
                        Say(Router()?"WAIT standalone":"WAIT ports");
                        previous=e.Message;
                    }
                }
                await Task.Delay(700,stop.Token);
            }
        } catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        finally {Detach();}
    }
    static int Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        if(args.SequenceEqual(new[]{"--self-test"})){SelfTest.Run();return 0;}
        if(args.Length!=2 || args[0] is not ("--owner" or "--fixture") || !Console.IsInputRedirected ||
           !int.TryParse(args[1],out var pid) || pid<=0 || pid==Environment.ProcessId)return 2;
        bool fixture=args[0]=="--fixture";
        using var parent=Process.GetProcessById(pid);
        if(parent.HasExited || parent.StartTime>Process.GetCurrentProcess().StartTime)return 2;
        using var instance=new Mutex(false,@"Local\AM4.Direct.Test.054"+(fixture?".Fixture":""),out var created);
        if(!created){Say("BUSY");return 5;}
        // Cooperate with the existing 0.2.53 supervisor without starting,
        // disabling, renaming or otherwise editing the task. A mutex must be
        // released by the thread that acquired it, hence the synchronous Main.
        using var legacy=new Mutex(false,fixture?@"Local\AM4.Direct.Test.054.RouterFixture":@"Local\AM4-Control-Managed-Bridge");
        try {
            if(!legacy.WaitOne(0)){Say("WAIT standalone");return 5;}
        } catch(AbandonedMutexException){}
        string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AM4-Control","DirectTest");
        string path=null;
        if(!fixture && !File.Exists(Path.Combine(dir,"logging.off"))){
            try{Directory.CreateDirectory(dir);path=Path.Combine(dir,"engine.jsonl");}catch(Exception){}
        }
        var log=new TraceLog(path);
        log.Log("start",new{pid=Environment.ProcessId,owner=pid,frequency=Stopwatch.Frequency,version="0.2.54.1"});
        Say("START "+(log.Active?"log":"quiet"));
        var app=new Engine(log,fixture);
        try { app.Run(parent).GetAwaiter().GetResult(); }
        finally { log.Dispose();legacy.ReleaseMutex();app.finished.Set(); }
        return 0;
    }
}
