using System.Text.Json;
using System.Text.Json.Nodes;
using static Guard;

// Explicit, offline tests. No selection of a live window and no MIDI open.
static partial class Checks
{
    static void Reject(Action attempt)
    {
        try{attempt();}catch(InvalidOperationException){return;}
        throw new Exception("Guard accepted invalid state.");
    }
    sealed partial class Fixture(Recipe recipe) : IScanEditor
    {
        public bool FailRestore,NoReadback,StopAfterStep,Block,Stopped;
        public int Steps,Sent;
        public readonly Knob P=new("Bypass","toggle","Off","4.2",true);
        public readonly View S=new(){Pid=77,Preset=89,Slot=0,Selected=0,Scene="S1",Identity="Amp 1A",Channel="A",
            Blocks=["AMP","","",""],Model="Shiver Clean",Page="Amp"};
        public void Set(string value)
        {
            S.Items=recipe.layout.Select(k=>k=="Bypass#0"?P with{Value=value}:new Knob(k.Split('#')[0],"knob","5.00",k,false)).ToArray();
        }
        public View Locked(View reference) {Check(reference.Context==S.Context,"Context");return S;}
        public void Step(Knob p,int d,Knob restore)
        {
            Steps++;
            if(restore!=null && FailRestore)return;
            Set(restore?.Value??"On");
            if(StopAfterStep)Stopped=true;
        }
        public JsonElement Simulate(object query)
        {
            var q=JsonSerializer.SerializeToElement(query);
            switch(q.GetProperty("op").GetString()){
                case "lookup":return JsonSerializer.SerializeToElement(new{entry=q.GetProperty("key").GetString()==recipe.key?recipe:null});
                case "open":return JsonSerializer.SerializeToElement(new{count=1});
                case "close":Closed=true;return JsonSerializer.SerializeToElement(new{ok=true});
                case "probe":
                    Check(q.GetProperty("key").GetString()==recipe.key && S.Find(P).Value=="Off","No premature send.");
                    var candidates=Block?new[]{"58/3","58/11"}:new[]{"58/3"};
                    string cmd=q.GetProperty("write").GetBoolean()?Evidence.Authorize(recipe,
                        q.GetProperty("layout").Deserialize<string[]>(),candidates,q.GetProperty("direction").GetInt32(),
                        q.GetProperty("before").GetString()):null;
                    if(cmd!=null){Sent++;Set("On");}
                    return JsonSerializer.SerializeToElement(new{cmd,expected=recipe.target,candidates});
                case "confirm": return JsonSerializer.SerializeToElement(new{verified=!NoReadback});
                case "restored": return JsonSerializer.SerializeToElement(new{verified=S.Find(P).Value=="Off"});
                case "start":case "undo":case "change":return JsonSerializer.SerializeToElement(new{ok=true});
                default:throw new Exception("Unexpected operation.");
            }
        }
        public JsonObject Test(string condition="")
        {
            Set("Off");
            var row=new JsonObject{["key"]=recipe.key,["conditional"]=condition,["value"]="Off"};
            var probe=new Probe(this,Simulate,_=>{},()=>Stopped);
            try{probe.Run(S,P,row,1);}
            catch(InvalidOperationException)when(FailRestore && probe.Unsafe){return row;}
            Check(!FailRestore && !probe.Unsafe && S.Find(P).Value=="Off","Unrestored fixture.");
            return row;
        }
    }
    public static void Run(Mapper mapper)
    {
        var reader=new Editor(_=>throw new Exception("Unexpected MIDI call."));
        Check(reader.Models.Contains("Shiver Clean") && Editor.Families.Count==19 &&
              Editor.Families.All(x=>Editor.Block(x.Value+" 1A")==x.Key) && Editor.Block("<Empty>")=="","Block parsing.");
        const string key="AMP|Shiver Clean|Amp|Bypass|toggle|0";
        var recipe=mapper.Call(new{op="lookup",key}).GetProperty("entry").Deserialize<Recipe>();
        Check(recipe.target=="58/3" && recipe.layout.Length==9,"Unexpected W2 mapping.");
        Reject(()=>mapper.Call(new{op="probe"}));
        NavigationTests(recipe);
        var f=new Fixture(recipe);
        var row=f.Test();
        Check(f.Sent==1 && f.Steps==3 && Results.Valid(row),"Reversible proof.");
        Check(!Results.Valid(new Fixture(recipe){NoReadback=true}.Test()),"Missing readback.");
        foreach(var g in new[]{new Fixture(recipe){FailRestore=true},new Fixture(recipe){Block=true},
                                new Fixture(recipe){StopAfterStep=true},new Fixture(recipe)}){
            string cond=g.FailRestore || g.Block || g.StopAfterStep?"":"Mode=2";
            Check(!Results.Valid(g.Test(cond)) && g.Sent==0,"Inhibited send.");
        }
        Check(Probe.SameDirection("1.20 dB","1.25 dB","1.30 dB") && !Probe.SameDirection("1","2","0"),"Direction.");
        f.S.CheckScratch(f.S,false);
        Reject(()=>f.S.Find(f.P with{Id="stale"}));
        var other=new Fixture(recipe);
        other.S.Channel="B"; Reject(()=>other.S.CheckScratch(f.S,false));
        other.S.Scene="S2"; Reject(()=>other.S.CheckScratch(f.S,true));
        other.S.Scene="S1"; other.S.Blocks[1]="DRV";Reject(()=>other.S.CheckScratch(f.S,true));
        var bass=new Knob("Bass","knob","5","4.3",true);
        var initial=reader.Arrange(f.S,[f.P,bass]);
        var hidden=reader.Arrange(f.S,[f.P]);
        Check(initial.Length==2 && hidden.Length==2 && hidden.Single(x=>x.Name=="Bass").Enabled==false,"Hidden slot.");
        f.S.Model="Another";
        Check(reader.Arrange(f.S,[f.P]).Length==1,"Cross-model contamination.");
        var dir=Directory.CreateTempSubdirectory("AM4-Mapper-Check-").FullName;
        try {
            var scope=new Scope("fixture","test",89,"S1",0,"AMP","A","Shiver Clean","Amp");
            var store=new Results(dir,scope);store.Begin("Type");
            store.Record(row);
            store.Record(new JsonObject{["key"]="gap",["status"]="unresolved"});
            var read=new Results(dir,scope);read.Begin("Resume");
            Check(read.Mode=="Type" && read.Verified==1 && read.Other==1 && read.Skip(key,"Retry") && !read.Skip("gap","Retry"),"Resume.");
            read.Export();
            var valid=JsonNode.Parse(File.ReadAllText(Path.Combine(dir,"verified.json")));
            Check(valid["mappings"].AsArray().Count==1 && (string)valid["approval"]=="pending","Unfiltered export.");
            Reject(()=>new Results(dir,scope with{channel="B"}).Begin("Resume"));
            var file=Directory.GetFiles(dir,"*.json",SearchOption.AllDirectories).First(x=>Path.GetFileNameWithoutExtension(x).Length==64);
            File.WriteAllText(file,File.ReadAllText(file).Replace("fixture","modified"));
            Reject(()=>new Results(dir,scope).Begin("Retry"));
        } finally {Directory.Delete(dir,true);}
    }
}
