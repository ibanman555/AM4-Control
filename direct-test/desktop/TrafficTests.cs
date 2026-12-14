using System.Text.Json;
using System.Text.Json.Nodes;
using static Guard;

static partial class Checks
{
    // No Windows handles or MIDI devices. Pack the same 40-byte payload shape
    // and exercise the actual decoder, command authorization and scan worker.
    sealed class SimulatedGain(Recipe r) : IProbeUI
    {
        public readonly List<Sample> History=[];
        public readonly List<int> Commands=[];
        public readonly View Panel=new(){Pid=17,Preset=96,Scene="S1",Slot=0,Selected=0,
            Identity="Amp 1A",Channel="A",Blocks=["AMP","","",""],Model="5F1 Tweed Champlifier",Page="Amp"};
        public Knob Gain=>Panel.Items.Single(x=>x.Name=="Gain");
        public int Wheels,Clock,RestoreReads,PartialCount;
        public string ChangedField;
        public View AfterReverse(View s){
            RestoreReads++;
            if(RestoreReads>PartialCount && ChangedField==null)return Panel;
            return new View{Pid=Panel.Pid,Preset=Panel.Preset,Slot=Panel.Slot,Scene=Panel.Scene,
                Blocks=Panel.Blocks,Selected=ChangedField==null?-1:Panel.Selected,Identity=Panel.Identity,
                Channel=ChangedField=="channel"?"B":Panel.Channel,Page=ChangedField=="page"?"Extras":Panel.Page,
                Model=ChangedField=="model"?"Shiver Clean":Panel.Model,
                Items=ChangedField=="control"?Panel.Items.Select(x=>x with{Id="new"}).ToArray():Panel.Items};
        }
        public bool Delayed,NoEdit,NoRead,NoFollow,Drift,ChangedScope,StopAfterWrite;
        int displayTick;
        ProbeTraffic traffic;
        public static byte[] Bytes(int b,int addr,int act,int raw,float value,string caption){
            var encoded=new byte[64];
            new byte[]{240,0,1,116,21,1,(byte)b,0,(byte)(addr&127),(byte)(addr>>7),(byte)act,0,0,0,40,0}.CopyTo(encoded,0);
            var payload=new byte[40];
            BitConverter.GetBytes((ushort)raw).CopyTo(payload,0);
            BitConverter.GetBytes(value).CopyTo(payload,4);
            System.Text.Encoding.UTF8.GetBytes(caption).CopyTo(payload,8);
            int acc=0,bits=0,n=16;
            foreach(byte p in payload){
                acc=acc<<8|p;bits+=8;
                while(bits>=7){bits-=7;encoded[n++]=(byte)((acc>>bits)&127);}
            }
            if(bits>0)encoded[n++]=(byte)((acc<<(7-bits))&127);
            for(int i=0;i<n;i++)encoded[n]^=(byte)(encoded[i]&127);
            encoded[n+1]=247;
            return encoded;
        }
        public void Set(string value){
            Panel.Items=[new("Gain","knob",value,"gain",true),new("Level","knob","-12.0 dB","level",true),new("Bypass","toggle","Off","switch",true)];
        }
        void SampleAt(int action,int value){
            var bytes=Bytes(58,11,action,(int)Math.Round(value*65.534),value/1000f,(value/100.0).ToString("F2",Inv));
            History.Add(Sample.Decode(History.Count+1,bytes));
        }
        void Send(string label,byte[] b){
            Check(Wire.Frame(b) && Wire.Word(b,6)==58 && Wire.Word(b,8)==11,"Incorrect wire address.");
            int act=b[10];Commands.Add(act);
            if(act==13){
                Check(Convert.ToHexString(b)=="F000017415013A000B000D00000000002DF7","Recorded read changed.");
                if(!NoRead)SampleAt(act,Commands.Contains(3) && !Commands.Contains(5)?501:500);
                return;
            }
            Check(act==3 || act==5,"Unexpected command.");
            int n=act==3?501:500;
            SampleAt(act,n);
            if(!NoFollow)SampleAt(13,n);
            if(act==5)Set("5.00");
            else if(Delayed)displayTick=Clock+1300;
            else if(!NoEdit)Set("5.01");
            if(Drift && act==3){SampleAt(13,510);Set("5.10");}
            if(ChangedScope && act==3)Panel.Channel="B";
        }
        public void Wait(int ms){
            Clock+=ms;
            if(displayTick>0 && Clock>=displayTick){Set("5.01");displayTick=0;}
        }
        public View Locked(View v){Check(Panel.Channel=="A","Channel changed.");return Panel;}
        public void Step(Knob p,int d,Knob restore=null){
            Wheels++;
            Check(!Commands.Contains(3),"Fine detent was undone with a wheel.");
            int n=restore==null?500+10*d:500;
            Set((n/100.0).ToString("F2",Inv));SampleAt(d==1?4:6,n);SampleAt(13,n);
        }
        public JsonElement Call(object q){
            traffic??=new ProbeTraffic(new Dictionary<string,Recipe>{{r.key,r}},Send);
            return JsonSerializer.SerializeToElement(traffic.Handle(JsonSerializer.SerializeToElement(q),History,History.Count));
        }
        public JsonObject Run(int attempt=1){
            Set("5.00");
            var row=new JsonObject{["key"]=r.key,["conditional"]=""};
            var p=new Probe(this,Call,Wait,()=>StopAfterWrite && Commands.Contains(3));
            try {p.Run(Panel,Gain,row,attempt,r,attempt>1);}
            catch(InvalidOperationException) when(ChangedScope || Drift || NoFollow && NoRead || PartialCount>0 || ChangedField!=null){
                row["halted"]=p.Unsafe;
            }
            return row;
        }
    }
    static void TrafficTests(Recipe recipe)
    {
        foreach(var sim in new[]{new SimulatedGain(recipe),new SimulatedGain(recipe){Delayed=true},
                 new SimulatedGain(recipe){NoFollow=true},new SimulatedGain(recipe){StopAfterWrite=true}}){
            var row=sim.Run();
            Check(Results.Valid(row) && sim.Wheels==2 && sim.Gain.Value=="5.00" &&
                sim.Commands.Where(a=>a!=13).SequenceEqual(new[]{3,5}) &&
                sim.Commands.Count(a=>a==13)==(sim.NoFollow?3:1),"Independent write or reversal failed.");
            Reject(()=>sim.Call(new{op="reverse",scope="wrong"}));
        }
        var transient=new SimulatedGain(recipe){PartialCount=2};
        var settled=transient.Run();
        Check(Results.Valid(settled) && (int)settled["incompleteRestoreReads"]==2 &&
            transient.RestoreReads==4 && transient.Commands.SequenceEqual(new[]{13,3,5}),
            "Failed to recover the restored Edit selection without another command.");
        foreach(string field in new[]{"channel","page","model","control",null}){
            var changed=new SimulatedGain(recipe){ChangedField=field,PartialCount=20};
            var halted=changed.Run();
            Check((bool)halted["halted"] && changed.RestoreReads==(field==null?7:1) &&
                (bool)halted["restored"]["verified"] && !Results.Valid(halted) &&
                changed.Commands.SequenceEqual(new[]{13,3,5}),"Unsafe retry after restoration.");
        }
        var quiet=new SimulatedGain(recipe){NoRead=true};
        Check(!Results.Valid(quiet.Run()) && quiet.Commands.SequenceEqual(new[]{13}),"Missing baseline authorized a write.");
        var retry=quiet.Run(2);
        Check(Results.Valid(retry) && (bool)retry["start"]["retained"] && quiet.Commands.SequenceEqual(new[]{13,3,5}),
              "Reversible retry lost its baseline.");
        var missing=new SimulatedGain(recipe){NoEdit=true};
        Check(!Results.Valid(missing.Run()) && missing.Gain.Value=="5.00" && missing.Commands.Last()==5,
            "Hardware alone cannot verify Edit.");
        foreach(var sim in new[]{new SimulatedGain(recipe){ChangedScope=true},new SimulatedGain(recipe){Drift=true}}){
            var row=sim.Run();
            Check((bool)row["halted"] && sim.Commands.Count(a=>a==3)==1 && !sim.Commands.Contains(5),
                "Conflicting response or changed channel was reversed.");
        }
        var invalid=SimulatedGain.Bytes(58,11,4,33422,.51f,"5.10");
        invalid[^2]^=1;
        Check(Sample.Decode(1,invalid)==null && Sample.Decode(1,invalid[..^1])==null,"Broken wheel accepted.");
        foreach(var (b,addr,off,on) in new[]{(58,3,"ENGAGED","BYPASSED"),(62,22,"--","MUTE"),(62,23,"--","MUTE")}){
            Sample Switch(int index,int act,bool enabled)=>Sample.Decode(index,SimulatedGain.Bytes(b,addr,act,0,enabled?1:0,enabled?on:off));
            Sample[] samples=[Switch(1,13,false),Switch(2,7,true),Switch(3,13,true),Switch(4,7,false),Switch(5,13,false)];
            var match=Cycle.Find(samples,0,1,3,"Off","On");
            Check(match.Length==1 && match[0].Complete,"Boolean payload ignored.");
            samples[2]=Sample.Decode(3,SimulatedGain.Bytes(b,addr,13,0,0,on));
            Check(Cycle.Find(samples,0,1,3,"Off","On").Length==0,"Inconsistent Boolean accepted.");
        }
        var min=recipe with{min=20,max=200};
        var low=new Knob("Low Cut","knob","20.0 Hz","low",true);
        Check(Probe.Direction(low,min,true,true)==1 && Probe.Direction(low,min,true,false)==1 &&
            Probe.Direction(low with{Value="200 Hz"},min,false,false)==-1,"Endpoint retry error.");
        var unknown=recipe with{target="62/75"};
        Check(DisplayRead.Request(unknown)==null,"Unapproved query.");
    }
}
