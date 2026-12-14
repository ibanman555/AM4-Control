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
        public int Steps,Sent,Delay,Observations;
        public bool MissingDisplay,WrongPanel;
        public Recipe Second;
        public readonly Knob P=new("Bypass","toggle","Off","4.2",true);
        public readonly View S=new(){Pid=77,Preset=89,Slot=0,Selected=0,Scene="S1",Identity="Amp 1A",Channel="A",
            Blocks=["AMP","","",""],Model="Shiver Clean",Page="Amp"};
        public void Set(string value)
        {
            var layout=WrongPanel?recipe.layout.Append("Unexpected#0"):recipe.layout;
            S.Items=layout.Select(k=>k=="Bypass#0"?P with{Value=value}:
                new Knob(k.Split('#')[0],"knob","5.00",k,Second!=null && k=="Gain#0")).ToArray();
        }
        public View Locked(View reference) {Check(reference.Context==S.Context,"Context");return S;}
        public void Step(Knob p,int d,Knob restore)
        {
            Steps++;
            if(Second!=null && p.Name=="Gain")return;  // Edit exposes no change on this control.
            if(restore!=null && FailRestore)return;
            Set(restore?.Value??"On");
            if(StopAfterStep)Stopped=true;
        }
        public JsonElement Simulate(object query)
        {
            var q=JsonSerializer.SerializeToElement(query);
            switch(q.GetProperty("op").GetString()){
                case "lookup":
                    string key=q.GetProperty("key").GetString();
                    return JsonSerializer.SerializeToElement(new{entry=key==recipe.key?recipe:key==Second?.key?Second:null});
                case "observe":
                    string phase=q.GetProperty("phase").GetString();
                    Observations++;
                    bool gain=q.GetProperty("key").GetString()==Second?.key;
                    var frame=new Wire.Display(58,gain?11:3,13,gain?500:phase=="changed"?1000:0,
                        gain?"5.00":phase=="changed"?"BYPASSED":"ENGAGED");
                    return JsonSerializer.SerializeToElement(PhaseReading.Read(
                        Observations<=Delay || (MissingDisplay && phase=="returned")?[]:[new(10,frame)],gain?"58/11":"58/3",9));
                case "open":return JsonSerializer.SerializeToElement(new{count=1});
                case "refresh":return JsonSerializer.SerializeToElement(new{sent=false});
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
                case "reverse":
                    Check(Sent==1 && S.Find(P).Value=="On","Unexpected reversal.");
                    Set("Off");
                    return JsonSerializer.SerializeToElement(new{cmd=recipe.minus,unchanged=false});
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
            try{probe.Run(S,P,row,1,recipe);}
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
        var late=new Fixture(recipe){Delay=2};
        var delayed=late.Test();
        Check(Results.Valid(delayed) && late.Sent==1 && (int)delayed["beforeMidi"]["extraWaitMs"]==320,
            "Delayed passive reply caused another change or was ignored.");
        var silent=new Fixture(recipe){MissingDisplay=true};
        var unproven=silent.Test();
        Check(!Results.Valid(unproven) && silent.Sent==0 && silent.Observations==19 &&
              unproven["reason"].ToString().Contains("no decoded"),"Missing restored display.");
        var mismatch=new Fixture(recipe){WrongPanel=true};
        Check(mismatch.Test()["reason"].ToString().Contains("Unexpected#0") && mismatch.Sent==0,"Unapproved layout.");
        var stale=new Observation(12,new Wire.Display(58,11,13,500,"5.00"));
        var unrelated=new Observation(13,new Wire.Display(58,12,13,500,"5.00"));
        var otherOnly=PhaseReading.Read([unrelated,stale],"58/11",12);
        Check(otherOnly.matches==0 && otherOnly.decoded==1 && !otherOnly.Matches("5.00",false),"Wrong address or stale reply.");
        var ack=stale with{index=14,frame=stale.frame with{action=3}};
        var action=PhaseReading.Read([ack,unrelated,stale],"58/11",11);
        Check(action.Matches("5.00",false) && !action.Matches("5.00",true),"Action cannot stand in for a display.");
        Recipe RecipeFor(string page,string name,string kind="knob")=>mapper.Call(new{op="lookup",
            key=$"AMP|5F1 Tweed Champlifier|{page}|{name}|{kind}|0"}).GetProperty("entry").Deserialize<Recipe>();
        var bypass=RecipeFor("Amp","Bypass","toggle");
        TrafficTests(RecipeFor("Amp","Gain"));
        LowCutTests();
        AmpSwitchTests(RecipeFor("GEQ","Off / On","toggle"),RecipeFor("Extras","Out Boost","toggle"));
        Check(bypass.layout.Length==3 && RecipeFor("GEQ","62").layout.Length==11 &&
            RecipeFor("Cab","Level").layout.Length==16,"Unexpected 5F1 reference.");
        var caseDir=Directory.CreateTempSubdirectory("AM4-bad-feedback-").FullName;
        try {
            var sim=new Fixture(bypass){Second=RecipeFor("Amp","Gain"),NoReadback=true,Reports=caseDir};
            sim.S.Model="5F1 Tweed Champlifier";
            var updates=new List<Update>();
            var run=new Scan(caseDir,"3.00","Full",false,sim.Simulate,updates.Add,null,sim,_=>{});
            Reject(run.Run);
            string summary=File.ReadAllText(Path.Combine(caseDir,"summary.txt"));
            Check(sim.Sent==1 && sim.Closed && !sim.CalledTypes && !sim.CalledNext &&
                summary.Contains("No verified round trip for 2 known addresses") && summary.Contains("Failed 2") &&
                summary.Contains("Pending 0") && updates.Any(u=>u.Counts?.Contains("Pending 2")==true) &&
                updates.Any(u=>u.Current?.StartsWith("1/3")==true) &&
                updates.Any(u=>u.Message?.Contains("No movement exposed by Edit")==true) &&
                updates.Any(u=>u.Message?.Contains("Missing matching hardware")==true),
                "Zero-verification run continued or hid an error.");
            Check(JsonNode.Parse(File.ReadAllText(Path.Combine(caseDir,"verified.json")))["mappings"].AsArray().Count==0,
                "Unverified candidate exported.");
        } finally {Directory.Delete(caseDir,true);}
        var f=new Fixture(recipe);
        var row=f.Test();
        Check(f.Sent==1 && f.Steps==2 && Results.Valid(row),"Reversible proof.");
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
