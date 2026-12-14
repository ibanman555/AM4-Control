using System.Text.Json;
using System.Text.Json.Nodes;
using static Guard;

static partial class Checks
{
    // The real scan, transport state machine, codec, checkpoint and exports
    // run against two simulated Edit pages. No MIDI ports or window handles.
    sealed class SwitchRig : IScanEditor
    {
        readonly Dictionary<string,Recipe> map;
        readonly ProbeTraffic traffic;
        readonly List<Sample> history=[];
        readonly View panel=new(){Pid=17,Preset=96,Scene="S1",Slot=0,Selected=0,EditVersion="1.01.01",
            Identity="Amp 1A",Channel="A",Blocks=["AMP","","",""],Model="5F1 Tweed Champlifier"};
        bool state;
        public bool StartOn,NoEdit,Missing,Wrong,Conflict,DropReverse,Stale,StopAfterSend;
        public Scan Running;
        public int Closed;
        public readonly List<(int Address,bool On)> Sends=[];
        public bool PickerUncertain=>false;
        public bool AllowReplacement{get;set;}
        public SwitchRig(Recipe eq,Recipe boost){
            map=new[]{eq,boost}.ToDictionary(r=>r.key);
            traffic=new(map,Send);
        }
        public View Initial()=>Page(panel,"GEQ");
        public View Read(bool loose=false)=>panel;
        public View Locked(View s){Check(!Stale || Sends.Count==0,"Simulated panel changed.");return panel;}
        public View Family(string key){Check(key=="AMP" && !AllowReplacement,"Unexpected block switch.");return panel;}
        public View Page(View s,string name){
            Check(name is "GEQ" or "Extras","Unexpected page.");
            panel.Page=name;
            var r=map.Values.Single(r=>r.key.Contains("|"+name+"|"));
            string label=r.key.Split('|')[3];
            state=StartOn;
            panel.Items=r.layout.Select(x=>x==label+"#0"?new Knob(label,"toggle",state?"On":"Off","target",true):
                new Knob(x.Split('#')[0],"knob","0",x,true)).ToArray();
            return panel;
        }
        public TypePlan Types(View s)=>throw new Exception("No TYPE allowed.");
        public View GridModel(View s,GridShape b,Cell c,string expected=null)=>throw new Exception("No grid allowed.");
        public View Model(View s,string name)=>throw new Exception("No model change allowed.");
        public void Step(Knob p,int d,Knob restore=null)=>throw new Exception("No switch click or wheel allowed.");
        void Send(string label,byte[] bytes){
            int addr=Wire.Word(bytes,8);
            Check(Wire.Frame(bytes) && Wire.Word(bytes,6)==58 && addr==(panel.Page=="GEQ"?133:150),"Switch address.");
            void Rx(int act,bool on)=>history.Add(Sample.Decode(history.Count+1,
                SimulatedGain.Bytes(58,addr,act,0,on?1:0,on?"ON":"OFF")));
            if(bytes[10]==13){
                if(Conflict)Rx(13,!state);
                if(!Missing)Rx(13,Wrong?!state:state);
                return;
            }
            Check(bytes.Length==23 && bytes[10]==2 && bytes[14]==4 &&
                Convert.ToHexString(bytes.AsSpan(16,5))==(state?"0000000000":"0000100378"),"Wrong Boolean command.");
            state=!state;
            Sends.Add((addr,state));
            if(StopAfterSend)Running.Stop=true;
            if(DropReverse && state==StartOn)return;
            Rx(2,state); // require a separate display read in this fixture
            if(!NoEdit)panel.Items=panel.Items.Select(k=>k.Id=="target"?k with{Value=state?"On":"Off"}:k).ToArray();
        }
        JsonElement Call(object command){
            var q=JsonSerializer.SerializeToElement(command);
            string op=q.GetProperty("op").GetString();
            if(op=="open")return JsonSerializer.SerializeToElement(new{count=map.Count});
            if(op=="close"){Closed++;return JsonSerializer.SerializeToElement(new{ok=true});}
            if(op=="lookup")return JsonSerializer.SerializeToElement(new{entry=map[q.GetProperty("key").GetString()]});
            return JsonSerializer.SerializeToElement(traffic.Handle(q,history,history.Count));
        }
        public JsonArray Test(bool fail=false){
            string dir=Directory.CreateTempSubdirectory("amp-switch-").FullName;
            try{
                Running=new Scan(dir,"3.00","Switches",false,Call,_=>{},null,this,_=>{});
                if(StopAfterSend){
                    try {Running.Run();throw new Exception("Ignored Stop.");}catch(OperationCanceledException){}
                }else if(fail)Reject(Running.Run);
                else Running.Run();
                Check(Closed==1 && !AllowReplacement,"Switch session leaked.");
                return JsonNode.Parse(File.ReadAllText(Path.Combine(dir,"verified.json")))["mappings"].AsArray();
            }finally{Directory.Delete(dir,true);}
        }
    }
    static void AmpSwitchTests(Recipe eq,Recipe boost){
        foreach(bool on in new[]{false,true}){
            var rig=new SwitchRig(eq,boost){StartOn=on};
            var entries=rig.Test();
            Check(rig.Sends.SequenceEqual(new[]{(133,!on),(133,on),(150,!on),(150,on)}) &&
                entries.Count==2 && entries.All(e=>Results.Valid(e.AsObject())),"Missing switch evidence.");
            var row=entries[0].AsObject();
            row["restoredEdit"]="unknown";
            Check(!Results.Valid(row),"Missing original Edit switch value.");
        }
        foreach(var rig in new[]{new SwitchRig(eq,boost){Missing=true},new SwitchRig(eq,boost){Wrong=true},
                new SwitchRig(eq,boost){Conflict=true}}){
            Check(rig.Test().Count==0 && rig.Sends.Count==0,"Unconfirmed baseline wrote a switch.");
        }
        var ignored=new SwitchRig(eq,boost){NoEdit=true};
        Check(ignored.Test().Count==0 && ignored.Sends.Count==4,"Hardware alone qualified.");
        var stale=new SwitchRig(eq,boost){Stale=true};
        Check(stale.Test(true).Count==0 && stale.Sends.Count==1,"Stale context wrote again.");
        var lost=new SwitchRig(eq,boost){DropReverse=true};
        Check(lost.Test(true).Count==0 && lost.Sends.Count==2,"Lost reverse did not halt.");
        var stopped=new SwitchRig(eq,boost){StopAfterSend=true};
        stopped.Test();
        Check(stopped.Sends.SequenceEqual(new[]{(133,true),(133,false)}),"Stop skipped switch restoration.");
        Check(!ProbeTraffic.AmpSwitch(eq with{target=boost.target}) &&
              !ProbeTraffic.AmpSwitch(eq with{plus=eq.minus}) &&
              !ProbeTraffic.AmpSwitch(eq with{key=eq.key.Replace("GEQ","Amp")}),"Wrong catalog binding.");
    }
}
