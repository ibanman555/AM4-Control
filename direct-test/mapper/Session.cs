using Windows.Devices.Midi;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;

sealed partial class Mapper : IDisposable
{
    MidiInPort input;
    IMidiOutPort output;
    Engine.PortWatch wi,wo;
    TraceLog log;
#if DESKTOP_MAPPER
    readonly Queue<Sample> history=new();
    ProbeTraffic traffic;
    (string label,byte[] bytes)? dispatch;
#else
    readonly Queue<Observation> history=new();
    long begin,change,undo,test;
    string liveAddress,beforeTest;
    int action;
#endif
    long index;
    readonly Dictionary<string,Recipe> table;
    static string Dir=>AppContext.BaseDirectory;
    static readonly string Local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AM4-Control","ParameterMapper");
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int MessageBox(IntPtr w,string text,string title,uint style);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(long xy);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    static void Require(bool b,string error){if(!b)throw new InvalidOperationException(error);}
    Mapper(){
        var data=File.ReadAllBytes(Path.Combine(Dir,"allow.json"));
        Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))==Catalog.Hash,"Catalog integrity check failed");
        table=JsonSerializer.Deserialize<Recipe[]>(data).ToDictionary(r=>r.key,StringComparer.OrdinalIgnoreCase);
    }
    void OnRx(MidiInPort p,MidiMessageReceivedEventArgs args){
        try{
            var bytes=args.Message.RawData.ToArray();
            lock(history){
                if(p!=input)return;
                long seq=++index;
#if DESKTOP_MAPPER
                var sample=Sample.Decode(seq,bytes);
                var frame=sample?.frame;
                if(sample!=null){history.Enqueue(sample);if(history.Count>16384)history.Dequeue();}
#else
                var frame=Wire.Decode(bytes);
                if(frame!=null){history.Enqueue(new(seq,frame));if(history.Count>16384)history.Dequeue();}
#endif
                if(log?.Active==true)log.Log("rx",new{seq,frame,hex=Convert.ToHexString(bytes)});
            }
        }catch(Exception e){log?.Log("rx_error",e.Message);}
    }
    async Task Open(bool logging,bool switches=false){
        Require(input==null&&!Engine.Router(),"Stop other AM4 bridges before scanning.");
        Require(Compatibility.MidiService()=="running","Check Windows MIDI Service (MidiSrv).");
        var i=await Engine.Find(true);var o=await Engine.Find(false);
        Require(i!=null&&o!=null,"Connect one AM4 MIDI In / Out pair.");
        wi=new Engine.PortWatch(true,i,i);wo=new Engine.PortWatch(false,o,o);
        input=await MidiInPort.FromIdAsync(i);output=await MidiOutPort.FromIdAsync(o);
        Require(input!=null&&output!=null,"Physical MIDI open failed");
        await Compatibility.CheckShared(i,o);
        Directory.CreateDirectory(Local);
#if DESKTOP_MAPPER
        string folder=Path.Combine(Local,"Desktop-0210");
        if(switches)folder=Path.Combine(folder,"Switches");
        Directory.CreateDirectory(folder);
        log=new TraceLog(logging?Path.Combine(folder,"capture.jsonl"):null,500000000);
#else
        log=new TraceLog(logging?Path.Combine(Local,"capture.jsonl"):null,500000000);
#endif
#if DESKTOP_MAPPER
        traffic=new ProbeTraffic(table,(label,b)=>{
            Require(dispatch==null && Wire.Frame(b),"Duplicate or invalid mapper frame.");
            dispatch=(label,b);
        });
#endif
        log.Log("start",new{frequency=Stopwatch.Frequency});
        input.MessageReceived+=OnRx;
    }
    // Target only a hit-tested child of the specific Edit window. No cursor
    // motion, foreground switch, keyboard automation or global input hooks.
    static void ScopedMessage(JsonElement q,bool menu){
        int n=q.GetProperty("pid").GetInt32(),x=q.GetProperty("x").GetInt32(),y=q.GetProperty("y").GetInt32();
        using var proc=Process.GetProcessById(n);
        Require(new[]{"AM4-Edit","AM4 Edit","AM4-Editor","AM4-Edit-x64"}.Contains(proc.ProcessName,StringComparer.OrdinalIgnoreCase),"Unexpected editor");
        var hwnd=WindowFromPoint((uint)x|((long)y<<32));
        GetWindowThreadProcessId(hwnd,out var pid);
        Require(n==pid&&(hwnd==proc.MainWindowHandle||IsChild(proc.MainWindowHandle,hwnd))&&x is >=-32768 and <=32767&&y is >=-32768 and <=32767,"Keep Edit unobstructed");
        int d=menu?0:q.GetProperty("direction").GetInt32();
        Require(menu||d==1||d==-1,"Invalid step");
        Require(PostMessage(hwnd,menu?0x007Bu:0x020Au,menu?hwnd:new IntPtr((120*d)<<16),new IntPtr((x&65535)|(y<<16))),"Cannot post to Edit");
    }
    object Handle(JsonElement q){
        var op=q.GetProperty("op").GetString();
        if(op=="lookup"){
            table.TryGetValue(q.GetProperty("key").GetString(),out var entry);
            return new{ok=true,entry};
        }
        if(op=="close"){Dispose();return new{ok=true};}
        if(op=="open"){
            try{Open(q.GetProperty("log").GetBoolean(),q.TryGetProperty("switches",out var sw) && sw.GetBoolean()).GetAwaiter().GetResult();}
            catch{Dispose();throw;}
            return new{ok=true,count=table.Count};
        }
        Require(input!=null&&!wi.Removed&&!wo.Removed,"AM4 disconnected. Reload disposable preset before resuming.");
        if(op=="menu"||op=="wheel"){ScopedMessage(q,op=="menu");return new{ok=true};}
#if DESKTOP_MAPPER
        object result;
        if(op is "refresh" or "ampSwitch" or "probe" or "reverse" or "extend" or "finishReverse")Require(!Engine.Router(),"Another bridge is running.");
        dispatch=null;
        lock(history) result=traffic.Handle(q,history,index);
        // No WinRT call under the receive lock. The scan has one worker.
        if(dispatch is {} item){
            dispatch=null;
            Require(!wi.Removed && !wo.Removed,"USB changed before dispatch.");
            log.Log("tx",new{item.label,hex=Convert.ToHexString(item.bytes)});
            output.SendBuffer(item.bytes.AsBuffer());
        }
        if(op!="observe" && op!="confirm" && op!="restored")log.Log(op=="start"?"probe_start":op,result);
        return result;
#else
        Observation[] frames;long now;
        lock(history){frames=history.ToArray();now=index;}
        if(op=="start"){begin=now;change=undo=test=0;liveAddress=null;}
        else if(op=="change"){change=now;}
        else if(op=="undo"){undo=now;}
        else if(op=="probe"){
            Require(test==0&&undo>0&&!Engine.Router(),"Stale probe or another bridge running");
            string Get(string k)=>q.GetProperty(k).GetString();
            string key=Get("key");table.TryGetValue(key,out var r);
            var candidates=Evidence.Candidates(frames,begin,change,undo,Get("before"),Get("after"));
            var cmd=Evidence.Authorize(r,q.GetProperty("layout").Deserialize<string[]>(),candidates,q.GetProperty("direction").GetInt32(),Get("before"));
            var samples=frames.Where(x=>x.index>begin&&candidates.Contains(Evidence.Key(x.frame))).TakeLast(24).ToArray();
            if(!q.GetProperty("write").GetBoolean())cmd=null;
            if(cmd!=null){
                Require(Evidence.Confirm(frames,undo,r.target,Get("before"),0),"Missing pre-write display readback");
                test=now;liveAddress=r.target;beforeTest=Get("before");action=int.Parse(cmd.Split(' ')[3]);
                Require(Wire.Run(cmd,b=>{
                    Require(!wi.Removed&&!wo.Removed&&Wire.Frame(b),"USB changed or invalid frame");
                    log.Log("tx",new{key,cmd,hex=Convert.ToHexString(b)});
                    output.SendBuffer(b.AsBuffer());
                }),"Invalid command");
            }
            log.Log("probe",new{key,cmd,candidates});
            return new{ok=true,cmd,candidates,expected=r?.target,samples,begin,change,undo,test};
        }
        else if(op=="confirm"||op=="restored"){
            Require(liveAddress!=null,"No active independent test");
            string caption=op=="confirm"?q.GetProperty("value").GetString():beforeTest;
            var ok=Evidence.Confirm(frames,op=="confirm"?test:Math.Max(test,undo),liveAddress,caption,op=="confirm"?action:0);
            return new{ok=true,verified=ok,samples=frames.Where(x=>x.index>test&&Evidence.Key(x.frame)==liveAddress).TakeLast(12)};
        }else throw new InvalidOperationException("Unknown operation");
        return new{ok=true,seq=now};
#endif
    }
    public void Dispose(){
        if(input!=null){input.MessageReceived-=OnRx;input.Dispose();input=null;}
        output?.Dispose();output=null;wi?.Dispose();wi=null;wo?.Dispose();wo=null;
        log?.Dispose();log=null;lock(history){history.Clear();index=0;}
    }
}
