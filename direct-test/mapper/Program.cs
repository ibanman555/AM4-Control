using Windows.Devices.Midi;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;

sealed class Mapper : IDisposable
{
    MidiInPort input;
    IMidiOutPort output;
    Engine.PortWatch wi,wo;
    readonly Queue<Observation> history=new();
    long index,begin,change,undo,test;
    TraceLog log;
    string liveAddress,beforeTest;
    int action;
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
            var frame=Wire.Decode(bytes);
            lock(history){
                if(p!=input)return;
                long seq=++index;
                if(frame!=null){history.Enqueue(new(seq,frame));if(history.Count>16384)history.Dequeue();}
                if(log?.Active==true)log.Log("rx",new{seq,frame,hex=Convert.ToHexString(bytes)});
            }
        }catch(Exception e){log?.Log("rx_error",e.Message);}
    }
    async Task Open(bool logging){
        Require(input==null&&!Engine.Router(),"Stop other AM4 bridges before scanning.");
        Require(Compatibility.MidiService()=="running","Check Windows MIDI Service (MidiSrv).");
        var i=await Engine.Find(true);var o=await Engine.Find(false);
        Require(i!=null&&o!=null,"Connect one AM4 MIDI In / Out pair.");
        wi=new Engine.PortWatch(true,i,i);wo=new Engine.PortWatch(false,o,o);
        input=await MidiInPort.FromIdAsync(i);output=await MidiOutPort.FromIdAsync(o);
        Require(input!=null&&output!=null,"Physical MIDI open failed");
        await Compatibility.CheckShared(i,o);
        Directory.CreateDirectory(Local);
        log=new TraceLog(logging?Path.Combine(Local,"capture.jsonl"):null,500000000);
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
            try{Open(q.GetProperty("log").GetBoolean()).GetAwaiter().GetResult();}
            catch{Dispose();throw;}
            return new{ok=true,count=table.Count};
        }
        Require(input!=null&&!wi.Removed&&!wo.Removed,"AM4 disconnected. Reload disposable preset before resuming.");
        if(op=="menu"||op=="wheel"){ScopedMessage(q,op=="menu");return new{ok=true};}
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
    }
    public void Dispose(){
        if(input!=null){input.MessageReceived-=OnRx;input.Dispose();input=null;}
        output?.Dispose();output=null;wi?.Dispose();wi=null;wo?.Dispose();wo=null;
        log?.Dispose();log=null;lock(history){history.Clear();index=0;}
    }
    int Run(bool smoke){
        var si=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Dir};
        foreach(string a in new[]{"-STA","-NoLogo","-NoProfile","-NonInteractive","-ExecutionPolicy","RemoteSigned","-File",Path.Combine(Dir,"Mapper.ps1"),"-ParentId",Environment.ProcessId.ToString()})si.ArgumentList.Add(a);
        if(smoke)si.ArgumentList.Add("-Smoke");
        using var ui=Process.Start(si);var errors=ui.StandardError.ReadToEndAsync();
        try{
            while(ui.StandardOutput.ReadLine() is string line){
                object result;
                try{using var doc=JsonDocument.Parse(line);result=Handle(doc.RootElement);}
                catch(Exception e){log?.Log("error",e.Message);result=new{ok=false,error=e.Message};}
                ui.StandardInput.WriteLine(JsonSerializer.Serialize(result));ui.StandardInput.Flush();
            }
            ui.WaitForExit();
            if(ui.ExitCode!=0)throw new Exception("Mapper UI could not run. "+errors.GetAwaiter().GetResult());
            return 0;
        } finally {if(!ui.HasExited)ui.StandardInput.Close();}
    }
    static int Main(string[] args){
        try{
            if(args.SequenceEqual(new[]{"--self-test"})){using var check=new Mapper();return check.table.Count>10000?0:2;}
            using var guard=new Mutex(false,@"Local\AM4.Direct.Test.054",out var unique);
            Require(unique,"Press Back in Direct Test or close the other mapper first.");
            using var bridge=new Mutex(false,@"Local\AM4-Control-Managed-Bridge");
            try{Require(bridge.WaitOne(0),"Stop the standalone Bridge first.");}catch(AbandonedMutexException){}
            try{using var mapper=new Mapper();return mapper.Run(args.SequenceEqual(new[]{"--ui-smoke"}));}finally{bridge.ReleaseMutex();}
        }catch(Exception e){if(args.Length==0)MessageBox(IntPtr.Zero,e.Message,"AM4 Parameter Mapper",16);
            else Console.Error.WriteLine(e);
            return 1;}
    }
}
