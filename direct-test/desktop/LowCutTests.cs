using System.Text.Json;
using System.Text.Json.Nodes;
using static Guard;
static partial class Checks
{
    sealed class LowCutSim : IProbeUI
    {
        readonly View v=new(){Channel="A",Page="Cab",Blocks=["AMP","","",""],Model="5F1 Tweed Champlifier"};
        readonly List<Sample> history=[];
        readonly ProbeTraffic traffic;
        readonly int side;
        int raw;
        public readonly List<int> Actions=[];
        public bool Conflict,Stop,Hidden;
        Knob Target=>v.Items[0];
        public LowCutSim(int side,string model="5F1 Tweed Champlifier"){
            v.Model=model;
            this.side=side;
            v.Items=[new("Low Cut","knob","20.0 Hz","cut",true,side)];
            var key=v.Catalog(Target);
            Recipe r=new(key,"62/"+(52+side),$"DIRECT 62 {52+side} 3 1",$"DIRECT 62 {52+side} 5 1",[Target.Layout],20,200,"hz");
            traffic=new(new Dictionary<string,Recipe>{{key,r}},(label,b)=>{
                int act=b[10];Actions.Add(act);
                Check(act is 13 or 3 or 5,"Unexpected fine step.");
                if(act!=13)raw+=act==3?64:-64;
                Record(act);
                if(act!=13)Record(13);
                if(Conflict && Actions.SequenceEqual(new[]{13,3,3,5})){raw=63;Record(13);}
            });
        }
        void Record(int action){
            string val=raw>=640?"20.5 Hz":raw>=128?"20.1 Hz":"20.0 Hz";
            v.Items[0]=Target with{Value=Hidden && raw==128?"20.0 Hz":val};
            history.Add(Sample.Decode(history.Count+1,SimulatedGain.Bytes(62,52+side,action,raw,raw/65534f,val)));
        }
        public View Locked(View s)=>v;
        public void Step(Knob k,int d,Knob restore=null){raw=restore==null?640:0;Record(d==1?4:6);Record(13);}
        JsonElement Call(object q)=>JsonSerializer.SerializeToElement(traffic.Handle(JsonSerializer.SerializeToElement(q),history,history.Count));
        public JsonObject Run(){
            var row=new JsonObject{["conditional"]=""};
            var probe=new Probe(this,Call,_=>{},()=>Stop && Actions.Contains(3));
            string key=v.Catalog(Target);
            probe.Run(v,Target,row,1,new Recipe(key,"62/"+(52+side),"","",[Target.Layout],20,200,"hz"));
            Check(raw==0,"Low Cut not restored.");
            return row;
        }
    }
    static void LowCutTests(){
        foreach(var model in new[]{"5F1 Tweed Champlifier","5F1 Tweed EC Champlifier","5F8 Tweed Bright"})
        foreach(var side in new[]{1,2}){
            var sim=new LowCutSim(side,model);
            var row=sim.Run();
            Check(Results.Valid(row) && sim.Actions.SequenceEqual(new[]{13,3,3,5,5}),"Low Cut sequence failed.");
            row.Remove("midRestore");Check(!Results.Valid(row),"Incomplete restore accepted.");
        }
        var stop=new LowCutSim(1){Stop=true};
        Check(!Results.Valid(stop.Run()) && stop.Actions.SequenceEqual(new[]{13,3,5}),"Stop ignored.");
        var conflict=new LowCutSim(2){Conflict=true};
        Reject(()=>conflict.Run());
        Check(conflict.Actions.SequenceEqual(new[]{13,3,3,5}),"Midpoint conflict ignored.");
        Check(!Results.Valid(new LowCutSim(2){Hidden=true}.Run()),"Missing Edit change accepted.");
    }
}
