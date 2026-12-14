using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Guard;

record Update(string Message=null,string Current=null,string Counts=null,int? Blocks=null,int? Models=null,
    string BlockLabel=null,string ModelLabel=null);
interface IScanEditor : IProbeUI
{
    View Initial();
    View Read(bool loose=false);
    bool PickerUncertain {get;}
    bool AllowReplacement {get;set;}
    View Family(string key);
    View Page(View original,string name);
    TypePlan Types(View original);
    View GridModel(View previous,GridShape board,Cell cell,string expected=null);
    View Model(View family,string name);
}
partial class Editor : IScanEditor {}
sealed class Scan(string directory,string firmware,string action,bool log,Func<object,JsonElement> rpc,Action<Update> show,
    Action uncover=null,IScanEditor simulated=null,Action<int> clock=null)
{
    public volatile bool Stop,Pause,ReportRequested;
    Results results;
    Probe probe;
    IScanEditor editor;
    void Note(string message){results?.Note(message);show(new(message));}

    bool Halt => Stop || feedbackBlocked || probe?.Unsafe==true || editor?.PickerUncertain==true;
    void Boundary()
    {
        while(!Halt){
            if(ReportRequested && results?.Mode!=null) {
                ReportRequested=false;
                results.Export();
                show(new("Reports updated at the last completed step."));
            }
            if(!Pause)break;
            Thread.Sleep(80);
        }
        if(Halt)throw new OperationCanceledException();
    }
    void Save(JsonObject row,bool complete=false)
    {
        results.Record(row);
        show(new(Counts:results.Counts));
        if(complete && (string)row["status"] is "failed" or "unresolved")
            Note($"{row["page"]} / {row["name"]}    {row["status"]}    {row["reason"]}");
    }
    void Gap(string key,string why)
    {
        Note($"{key}    {why}");
        Save(new(){{"key","gap|"+key},{"status","unresolved"},{"reason",why}});
    }
    string position="";
    readonly HashSet<string> attemptedTargets=new();
    bool feedbackBlocked;
    void CheckFeedback()
    {
        if(results.Mode=="Type" || results.Verified!=0 || attemptedTargets.Count<2)return;
        feedbackBlocked=true;
        throw new InvalidOperationException($"No verified round trip for {attemptedTargets.Count} known addresses. Stopped before changing TYPE or block. See summary.txt.");
    }
    void Parameter(View s,Knob p,string condition="")
    {
        Boundary();
        string catalog=s.Catalog(p),key=$"{catalog}|{s.Channel}|{s.Scene}|{condition}";
        if(results.Skip(key,action))return;
        show(new(Current:$"{position}   {s.Family}   {s.Model}   /   {s.Page}   /   {p.Name}   {condition}"));
        var recipe=rpc(new{op="lookup",key=catalog}).GetProperty("entry").Deserialize<Recipe>();
        JsonObject Row()=>new(){
            ["key"]=key,["status"]="unresolved",["block"]=s.Family,["model"]=s.Model,["page"]=s.Page,
            ["name"]=p.Name,["identifier"]=p.Id,["kind"]=p.Kind,["side"]=p.Side,["channel"]=s.Channel,["scene"]=s.Scene,
            ["value"]=p.Value,["min"]=p.Min,["max"]=p.Max,["units"]=Regex.Replace(p.Value,@"^[ +-]?[0-9.,]+\s*",""),
            ["conditional"]=condition,["expected"]=recipe?.target,["catalogMin"]=recipe?.min,
            ["catalogMax"]=recipe?.max,["catalogUnit"]=recipe?.unit,["catalogChoices"]=JsonSerializer.SerializeToNode(recipe?.options)};
        var r=Row();
        if(results.Mode=="Validate" && recipe==null){r["reason"]="No eligible recipe. No probe.";Save(r,true);return;}
        if(!p.Enabled){r["status"]="disabled";r["reason"]="Disabled, hidden or ambiguous control.";Save(r);return;}
        if(condition=="" && recipe!=null)attemptedTargets.Add(recipe.target);
        JsonObject previous=null;
        for(int attempt=1;attempt<=2;attempt++){
            Boundary();
            r=Row();r["attempt"]=attempt;
            if(previous!=null)r["firstAttempt"]=previous;
            try {probe.Run(s,p,r,attempt,recipe,previous?["alternate"]!=null);}
            catch(OperationCanceledException) when(Stop){throw;}
            catch(Exception ex){
                r["status"]="failed";
                r["reason"]=string.IsNullOrWhiteSpace(ex.Message)?$"{ex.GetType().Name} (0x{ex.HResult:X8})":ex.Message;
            }
            bool done=probe.Unsafe || Stop || attempt==2 || r["probe"]?["cmd"]!=null || r["probe"]?["candidates"]?.AsArray().Count>0;
            Save(r,done);
            if(probe.Unsafe)throw new InvalidOperationException("Restore uncertain. "+r["reason"]);
            if(done)break;
            previous=r;
            Thread.Sleep(330);
        }
        Boundary();
        if(condition!="" || p.Kind is not ("toggle" or "choice") || r["alternate"]==null ||
            (string)r["alternate"]==(string)r["value"])return;
        var altKeys=r["alternateLayout"].Deserialize<string[]>().Except(s.Items.Where(q=>q.Enabled).Select(q=>q.Key)).ToHashSet();
        var current=editor.Locked(s);
        var newPages=r["alternatePages"].Deserialize<string[]>().Except(current.Pages.Keys).ToArray();
        bool mode=Regex.IsMatch(p.Name,"mode|stack|type|voicing",RegexOptions.IgnoreCase);
        if(altKeys.Count==0 && newPages.Length==0 && !mode)return;
        int d=(int)r["direction"];
        var original=current.Find(p);
        Check(original.Value==(string)r["value"],"Selector changed outside scan.");
        Boundary();
        try {
            editor.Step(original,d);Thread.Sleep(400);
            var alt=editor.Locked(s);
            Check(alt.Find(p).Value==(string)r["alternate"],"Conditional view changed.");
            string cond=p.Name+"="+r["alternate"];
            foreach(var q in alt.Items.Where(q=>q.Enabled && q.Key!=p.Key && (mode || altKeys.Contains(q.Key))))
                Parameter(alt,q,cond);
            foreach(var name in newPages){
                Boundary();
                var next=editor.Page(alt,name);
                foreach(var q in next.Items)Parameter(next,q,cond);
            }
        } finally {
            if(!probe.Unsafe){
                try {
                    if(newPages.Length>0)editor.Page(s,s.Page);
                    probe.Restore(s,original,d);
                } catch {Stop=true;throw;}
            }
        }
    }
    void SwitchTest(View start)
    {
        int n=0;
        foreach(var (page,label) in new[]{("GEQ","Off / On"),("Extras","Out Boost")}){
            Boundary();
            var view=editor.Page(start,page);
            var found=view.Items.Where(k=>k.Name==label && k.Kind=="toggle" && k.Side==0 && k.Enabled).ToArray();
            position=$"{++n}/2";
            if(found.Length!=1)Gap(page+" "+label,"Missing or ambiguous AMP switch.");
            else Parameter(view,found[0]);
            results.Export();
            show(new(Models:50*n,ModelLabel:position));
        }
        Boundary();
        editor.Page(start,start.Page);
        show(new(results.Verified==2?"Both AMP switches verified and restored.":"Switch test incomplete. Check summary.txt.",Blocks:100));
    }
    void Pages(View s)
    {
        var list=new List<string>{s.Page};
        for(int i=0;i<list.Count && i<64;i++){
            Boundary();
            var view=editor.Page(s,list[i]);
            foreach(var (name,node) in view.Pages){
                if(!node.Current.IsEnabled){Gap(view.Family+" "+view.Model+" "+name,"Page disabled.");continue;}
                if(!list.Contains(name))list.Add(name);
            }
            Inventory(view);
            Note($"{view.Family}   {view.Model}   {view.Page}   {view.Items.Length} controls.");
            if(firstPanel && view.Items.Length>0){results.Export();firstPanel=false;}
            if(view.Items.Length==0)Gap(view.Context,"No accessible controls.");
            for(int k=0;k<view.Items.Length;k++){
                position=$"{k+1}/{view.Items.Length}";
                Parameter(view,view.Items[k]);
            }
            if(results.Verified==0 && attemptedTargets.Count>0)results.Export();
        }
        if(list.Count>64)Gap(s.Context,"More than 64 pages. Remaining pages untested.");
        editor.Page(s,s.Page);
    }
    internal static string[] Order(string first,string mode)
    {
        if(mode is "Type" or "Block")return [first];
        return (first==""?Editor.Families.Keys.AsEnumerable():Editor.Families.Keys.Prepend(first)).Distinct().ToArray();
    }
    // Write every live control to disk before probing the first one. A late
    // navigation fault cannot turn a real panel into an empty scan.
    void Inventory(View view)
    {
        foreach(var p in view.Items) {
            var key=$"{view.Catalog(p)}|{view.Channel}|{view.Scene}|";
            if(results.Exists(key) || action=="Retry")continue;
            var recipe=rpc(new{op="lookup",key=view.Catalog(p)}).GetProperty("entry").Deserialize<Recipe>();
            if(recipe!=null && checkedLayout.Add(view.Context) &&
                Probe.LayoutProblem(recipe,Probe.Layout(view)) is string mismatch)
                Note($"{view.Model} / {view.Page}    {mismatch} Direct writes inhibited for mismatched controls.");
            Save(new(){["key"]=key,["status"]=p.Enabled?"pending":"disabled",["block"]=view.Family,
                ["model"]=view.Model,["page"]=view.Page,["name"]=p.Name,["identifier"]=p.Id,
                ["kind"]=p.Kind,["side"]=p.Side,["channel"]=view.Channel,["scene"]=view.Scene,["value"]=p.Value,
                ["min"]=p.Min,["max"]=p.Max,["expected"]=recipe?.target,["conditional"]="",
                ["reason"]=p.Enabled?"Observed before probing. Verification pending.":"Inactive in this context."});
        }
    }
    bool firstPanel=true;
    readonly HashSet<string> checkedLayout=new();
    void Family(string key)
    {
        var initial=editor.Family(key);
        Note($"{key}   {initial.Model}   Starting with the loaded panel.");
        show(new(Models:-1,ModelLabel:$"{key}    First model"));
        var visited=new HashSet<string>();
        void Visit(View view)
        {
            Boundary();
            if(!visited.Add(view.Model))return;
            Pages(view);
            CheckFeedback();
        }
        // The selected type is useful even when Edit offers no picker at all.
        Visit(initial);
        if(results.Probed==0 && action is not ("Resume" or "Retry")){
            Gap(key+" feedback","No confirmed Edit step on the starting model. No TYPE change attempted.");
            return;
        }
        if(results.Mode=="Type"){show(new(Models:100,ModelLabel:$"{key}    1 of 1"));return;}
        Boundary();
        if(initial.Model==""){
            if(initial.Family!="PEQ")Gap(key+" TYPE","No exposed TYPE selector. Only the loaded panel was scanned.");
            show(new(Models:100));return;
        }
        TypePlan plan;
        try {plan=editor.Types(initial);}
        catch(Exception ex) when(!Halt) {
            editor.Locked(initial);
            Gap(key+" TYPE",ex.Message+" Loaded model retained.");
            return;
        }
        if(plan.Count==0){Gap(key+" TYPE","No accessible alternatives.");return;}
        var current=initial;
        void Progress(int n)=>show(new(Models:100*n/plan.Count,ModelLabel:$"{key}    {n} / {plan.Count}"));
        Progress(0);
        try {
            int done=0,unchanged=0;
            if(plan.IsGrid){
                foreach(var cell in plan.Grid.All){
                    Boundary();
                    var next=editor.GridModel(current,plan.Grid,cell);
                    Check(next.Target==initial.Target && next.Model!="","Unconfirmed grid target.");
                    unchanged=next.Model==current.Model?unchanged+1:0;
                    current=next;
                    if(unchanged>=3) {
                        Gap(key+" grid","Three successive cells did not change TYPE. No more cells attempted.");
                        break;
                    }
                    Visit(current);
                    Progress(++done);
                }
                Note($"{key}   {visited.Count} distinct models read from Edit. Blank or hidden cells are unverified.");
            } else {
                foreach(string name in plan.Names){
                    Boundary();
                    if(!visited.Contains(name)){
                        current=editor.Model(initial,name);
                        Visit(current);
                    }
                    Progress(++done);
                }
            }
        }finally{
            if(!Halt){
                var original=editor.Model(initial,initial.Model);
                editor.Page(original,initial.Page);
            }
        }
    }
    public void Export() { Check(results!=null,"No reports yet.");results.Export(); }
    public void Run()
    {
        Check(!string.IsNullOrWhiteSpace(firmware),"Enter firmware.");
        editor=simulated??new Editor(rpc,Note,uncover,()=>Stop);
        probe=new Probe(editor,rpc,clock??Thread.Sleep,()=>Stop);
        var start=editor.Initial();
        Check(start.Family!="" || action is not ("Type" or "Block"),"Selected scans require a block.");
        if(action=="Switches"){
            start.CheckScratch(start,false);
            Check(start.Family=="AMP" && start.Model!="","Select one disposable AMP block in FX Edit.");
        }
        if(start.Family!="")start=editor.Family(start.Family);
        var scope=new Scope(firmware,start.EditVersion,start.Preset,start.Scene,start.Slot,start.Family,start.Channel,start.Model,start.Page);
        results=new Results(directory,scope);
        show(new($"Scratch {(char)('A'+start.Preset/4)}{1+start.Preset%4}  {start.Scene}     Edit {start.EditVersion}    AM4 {firmware}"));
        Boundary();
        var opened=rpc(new{op="open",log,switches=action=="Switches"});
        show(new($"Physical ports open. {opened.GetProperty("count")} eligible recipes."));
        bool began=false,familiesComplete=false;
        try {
            results.Begin(action);
            began=true;
            editor.AllowReplacement=results.Mode is "Full" or "Validate";
            if(results.Mode=="Switches"){
                Check(start.Family=="AMP" && action=="Switches","Use Test AMP switches for a new quick check.");
                Note($"Testing only GEQ and Out Boost on {start.Model}.");
                SwitchTest(start);
                return;
            }
            string[] families=Order(start.Family,results.Mode);
            Note($"Starting {results.Mode} with {start.Family} {start.Model} in slot {start.Slot+1}.");
            results.Export();
            for(int i=0;i<families.Length;i++){
                Boundary();
                string family=families[i];
                show(new(BlockLabel:$"Block {i+1} of {families.Length}",Models:-1,ModelLabel:family));
                try { Family(family); }
                catch(Exception e) when(e is not OperationCanceledException) {
                    Gap(family,e.Message);
                    if(Halt)throw;
                    CheckFeedback();
                    var check=editor.Read(true);
                    Check(check.Family==family && check.Selected==start.Slot,"Block choice could not be confirmed. Stopped.");
                    check.CheckScratch(start,false);
                }
                if(i==0 && results.Probed==0 && action is not ("Resume" or "Retry"))
                    throw new InvalidOperationException("No confirmed Edit step on the first block. Stopped before replacing it.");
                Boundary();
                show(new(Blocks:100*(i+1)/families.Length));
            }
            familiesComplete=true;
            show(new("End of accessible list. Check gaps in the reports."));
        } catch(Exception ex) {
            if(began)Note(ex is OperationCanceledException?"Stopped at a restoration boundary.":"Stopped. "+ex.Message);
            throw;
        } finally {
            try {
                if(began && results.Mode!="Switches" && !Halt && start.Family!="" && editor.Read(true).Family!="") {
                    var actual=editor.Read();
                    Check(actual.Family==start.Family || familiesComplete,"No block replacement after an interrupted scan.");
                    var chosen=editor.Family(start.Family);
                    Check(chosen.Target==start.Target,"Channel changed. Cannot reselect original type.");
                    var restored=editor.Model(chosen,start.Model);
                    editor.Page(restored,start.Page);
                }
            } catch(Exception ex){Note("Could not reselect initial layout. "+ex.Message);}
            try { rpc(new{op="close"}); }
            finally { if(began){results.Export();show(new("Local reports written.",Counts:results.Counts));} }
        }
    }
}
