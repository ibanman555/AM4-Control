using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Guard;

record Update(string Message=null,string Current=null,string Counts=null,int? Blocks=null,int? Models=null);
sealed class Scan(string directory,string firmware,string action,bool log,Func<object,JsonElement> rpc,Action<Update> show)
{
    public volatile bool Stop,Pause;
    Results results;
    Probe probe;
    Editor editor;

    bool Halt => Stop || probe?.Unsafe==true;
    void Boundary()
    {
        while(Pause && !Halt)Thread.Sleep(80);
        if(Halt)throw new OperationCanceledException();
    }
    void Save(JsonObject row)
    {
        results.Record(row);
        show(new(Counts:results.Counts));
    }
    void Gap(string key,string why)
    {
        show(new($"{key}    {why}"));
        Save(new(){{"key","gap|"+key},{"status","unresolved"},{"reason",why}});
    }
    void Parameter(View s,Knob p,string condition="")
    {
        Boundary();
        string catalog=s.Catalog(p),key=$"{catalog}|{s.Channel}|{s.Scene}|{condition}";
        if(results.Skip(key,action))return;
        show(new(Current:$"{s.Family}   {s.Model}   /   {s.Page}   /   {p.Name}   {condition}"));
        var recipe=rpc(new{op="lookup",key=catalog}).GetProperty("entry").Deserialize<Recipe>();
        JsonObject Row()=>new(){
            ["key"]=key,["status"]="unresolved",["block"]=s.Family,["model"]=s.Model,["page"]=s.Page,
            ["name"]=p.Name,["identifier"]=p.Id,["kind"]=p.Kind,["side"]=p.Side,["channel"]=s.Channel,["scene"]=s.Scene,
            ["value"]=p.Value,["min"]=p.Min,["max"]=p.Max,["units"]=Regex.Replace(p.Value,@"^[ +-]?[0-9.,]+\s*",""),
            ["conditional"]=condition,["expected"]=recipe?.target,["catalogMin"]=recipe?.min,
            ["catalogMax"]=recipe?.max,["catalogUnit"]=recipe?.unit,["catalogChoices"]=JsonSerializer.SerializeToNode(recipe?.options)};
        var r=Row();
        if(results.Mode=="Validate" && recipe==null){r["reason"]="No eligible recipe. No probe.";Save(r);return;}
        if(!p.Enabled){r["status"]="disabled";r["reason"]="Disabled, hidden or ambiguous control.";Save(r);return;}
        for(int attempt=1;attempt<=2;attempt++){
            Boundary();
            r=Row();r["attempt"]=attempt;
            try {probe.Run(s,p,r,attempt);}
            catch(OperationCanceledException) when(Stop){throw;}
            catch(Exception ex){r["status"]="failed";r["reason"]=ex.Message;}
            Save(r);
            if(probe.Unsafe)throw new InvalidOperationException("Restore uncertain. "+r["reason"]);
            if(Stop || r["probe"]?["cmd"]!=null || r["probe"]?["candidates"]?.AsArray().Count>0)break;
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
            if(view.Items.Length==0)Gap(view.Context,"No accessible controls.");
            foreach(var q in view.Items)Parameter(view,q);
        }
        if(list.Count>64)Gap(s.Context,"More than 64 pages. Remaining pages untested.");
        editor.Page(s,s.Page);
    }
    void Family(string key)
    {
        var initial=editor.Family(key);
        string[] names=[initial.Model];
        if(results.Mode!="Type"){
            var choices=editor.Types(initial);
            if(choices.Length>0)names=choices.Distinct().ToArray();
            else Gap(key+" TYPE","No accessible type list. Scanning current view.");
        }
        show(new($"{key}    {names.Length} visible type entries",Models:0));
        try {
            for(int i=0;i<names.Length;i++){
                Boundary();
                try { Pages(editor.Model(initial,names[i])); }
                catch(Exception e) when(!Halt) {
                    Gap($"{key} {names[i]}",e.Message);
                    Check(editor.Read().Target==initial.Target,"Target changed. Aborting scan.");
                }
                show(new(Models:100*(i+1)/names.Length));
            }
        } finally {
            if(!probe.Unsafe) {
                var original=editor.Model(initial,initial.Model);
                editor.Page(original,initial.Page);
            }
        }
    }
    public void Export() { Check(results!=null,"No reports yet.");results.Export(); }
    public void Run()
    {
        Check(!string.IsNullOrWhiteSpace(firmware),"Enter firmware.");
        editor=new Editor(rpc);
        probe=new Probe(editor,rpc,Thread.Sleep,()=>Stop);
        var start=editor.Initial();
        Check(start.Family!="" || action is not ("Type" or "Block"),"Selected scans require a block.");
        if(start.Family!="")start=editor.Family(start.Family);
        var scope=new Scope(firmware,start.EditVersion,start.Preset,start.Scene,start.Slot,start.Family,start.Channel,start.Model,start.Page);
        results=new Results(directory,scope);
        show(new($"Scratch {(char)('A'+start.Preset/4)}{1+start.Preset%4}  {start.Scene}     Edit {start.EditVersion}    AM4 {firmware}"));
        Boundary();
        var opened=rpc(new{op="open",log});
        show(new($"Physical ports open. {opened.GetProperty("count")} eligible recipes."));
        bool began=false;
        try {
            results.Begin(action);
            began=true;
            string[] families=results.Mode is "Block" or "Type"?[start.Family]:Editor.Families.Keys.ToArray();
            for(int i=0;i<families.Length;i++){
                Boundary();
                string family=families[i];
                try { Family(family); }
                catch(Exception e) when(!Halt) {
                    Gap(family,e.Message);
                    var check=editor.Read(true);
                    Check(check.Family==family,"Block choice could not be confirmed. Stopped.");
                }
                show(new(Blocks:100*(i+1)/families.Length));
            }
            show(new("End of accessible list. Check gaps in the reports."));
        } finally {
            try {
                if(began && !probe.Unsafe && start.Family!="") {
                    var chosen=editor.Family(start.Family);
                    Check(chosen.Target==start.Target,"Channel changed. Cannot reselect original type.");
                    var restored=editor.Model(chosen,start.Model);
                    editor.Page(restored,start.Page);
                }
            } catch(Exception ex){show(new("Could not reselect initial layout. "+ex.Message));}
            try { rpc(new{op="close"}); }
            finally { if(began){results.Export();show(new("Local reports written.",Counts:results.Counts));} }
        }
    }
}
