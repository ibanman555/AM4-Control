using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Guard;

interface IProbeUI
{
    View Locked(View s);
    void Step(Knob p,int direction,Knob restore=null);
    void SwitchWheel(View s,Knob p,int direction,bool restoring)
        =>throw new InvalidOperationException("Switch wheel unavailable.");
}
partial class Editor : IProbeUI {}
// Newest first. An old frame or a reply from a different parameter cannot
// satisfy the wait. Eligibility still comes exclusively from the MIDI session.
record PhaseReading(long boundary,int decoded,int matches,Observation latest)
{
    public static PhaseReading Read(Observation[] newest,string target,long boundary)
    {
        var fresh=newest.Where(x=>x.index>boundary).ToArray();
        var hits=fresh.Where(x=>Evidence.Key(x.frame)==target).ToArray();
        return new(boundary,fresh.Length,hits.Length,hits.FirstOrDefault());
    }
    public bool Matches(string value,bool display) => latest!=null && (!display || latest.frame.action==13)
        && Sample.Caption(Evidence.Key(latest.frame),latest.frame.caption)==Evidence.Normalize(value);
    public string Problem(string phase,string value,bool display)
    {
        if(latest==null)return decoded==0?$"{phase} had no decoded AM4 replies.":$"{phase} had no reply at the catalog address.";
        if(display && latest.frame.action!=13)return $"{phase} is missing a fresh display readback.";
        return Matches(value,display)?null:$"{phase} showed '{latest.frame.caption}' on MIDI and '{value}' in Edit.";
    }
}
sealed class Probe(IProbeUI editor,Func<object,JsonElement> rpc,Action<int> wait,Func<bool> stopped)
{
    string Observe(JsonObject row,string key,string phase,string value,int retries)
    {
        bool display=phase=="returned";
        int extra=0;
        while(true){
            var sample=rpc(new{op="observe",key,phase}).Deserialize<PhaseReading>();
            string issue=sample.Problem(phase,value,display);
            if(phase=="before" && sample.latest==null && extra==0 && !stopped() && row["layoutIssue"]==null)
                row["baselineRead"]=JsonSerializer.SerializeToNode(rpc(new{op="refresh",key,phase}));
            if(issue==null || extra>=retries || stopped()){
                row[phase+"Midi"]=JsonSerializer.SerializeToNode(new{sample,extraWaitMs=160*extra,issue});
                return issue;
            }
            wait(160);
            extra++;
        }
    }
    public static string[] Layout(View view)
    {
        var all=view.Items;
        // Inactive 5F1 Blend placeholders appeared as a pair on 3.00. Both
        // must be disabled and NA. No other extra slot is ignored.
        if(view.Family=="AMP" && view.Page=="Cab" &&
           new[]{1,2}.All(side=>all.Count(k=>k.Name==$"Cab {side} Blend" && k.Side==side &&
             k.Kind=="knob" && !k.Enabled && k.Value=="NA" && k.Node!=null)==1))
            return all.Where(k=>k.Layout is not ("Cab 1 Blend#1" or "Cab 2 Blend#2")).Select(k=>k.Layout).ToArray();
        return all.Select(k=>k.Layout).ToArray();
    }
    internal static int Direction(Knob p,Recipe recipe,bool retry,bool previouslyMoved)
    {
        int d=Evidence.Normalize(p.Value)=="on" || (p.Raw.HasValue && p.Raw>=p.Max)?-1:1;
        if(p.Kind=="toggle")return d;
        if(recipe?.min is double lo && recipe.max is double hi && hi>lo &&
           double.TryParse(Regex.Match(p.Value.Replace('−','-').Replace(',','.'),@"^\s*[+-]?\d+(?:\.\d+)?").Value,
                 System.Globalization.NumberStyles.Float,Inv,out var val)) {
            if(val==lo)return 1;
            if(val==hi)return -1;
        }
        return retry && !previouslyMoved?-d:d;
    }
    internal static string LayoutProblem(Recipe recipe,string[] active)
    {
        if(recipe==null)return "No eligible recipe for this control.";
        if(recipe.layout.Order().SequenceEqual(active.Order()))return null;
        var missing=recipe.layout.Except(active);
        var extra=active.Except(recipe.layout);
        return $"Layout mismatch. Expected {recipe.layout.Length}, found {active.Length}. Extra [{string.Join(", ",extra)}]. Missing [{string.Join(", ",missing)}].";
    }
    public bool Unsafe {get;private set;}
    internal static bool SwitchRetry(JsonObject row,string key,string target,bool baseline)
    {
        var old=row["firstAttempt"];
        return baseline && old!=null && (int?)row["attempt"]==2 &&
            (string)row["conditional"]=="" && row["layoutIssue"]==null &&
            (key,target) is (("GEQ|Off / On","58/133") or ("Extras|Out Boost","58/150")) &&
            (string)old["identifier"]==(string)row["identifier"] && (string)old["value"]==(string)row["value"] &&
            old["alternate"]==null && old["probe"]==null && old["layoutIssue"]==null &&
            (string)old["reason"]=="No movement exposed by Edit." &&
            old["beforeMidi"]?["sample"]?["latest"]!=null && old["beforeMidi"]["issue"]==null &&
            (int?)old["changedMidi"]?["sample"]?["matches"]==0;
    }
    public void Restore(View s,Knob original,int d,bool wheel=false)
    {
        try {
            var now=editor.Locked(s).Find(original);
            if(!now.Same(original)){
                if(wheel)editor.SwitchWheel(s,now,-d,true);
                else editor.Step(now,-d,original);
                wait(410);
                now=editor.Locked(s).Find(original);
            }
            Check(now.Same(original),"Could not restore "+original.Name);
        } catch { Unsafe=true;throw; }
    }
    internal static bool SameDirection(params string[] values)
    {
        var a=new List<double>();
        foreach(string val in values) {
            var m=Regex.Match(val,@"^\s*([+-]?\d+(?:[.,]\d+)?)");
            if(!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',','.'),System.Globalization.NumberStyles.Float,Inv,out double n))return false;
            a.Add(n);
        }
        return a.Count==3 && (a[1]-a[0])*(a[2]-a[0])>0;
    }
    void Undo(View s,Knob original,int d,bool wheel)
    {
        try {
            try {rpc(new{op="undo"});}
            finally {Restore(s,original,d,wheel);}
            wait(370);
            Check(editor.Locked(s).Find(original).Same(original),"Delayed movement after restoration.");
        } catch { Unsafe=true;throw; }
    }
    public void Run(View s,Knob p,JsonObject row,int attempt,Recipe recipe=null,bool previouslyMoved=false)
    {
        var original=editor.Locked(s).Find(p);
        int d=Direction(original,recipe,attempt>1,previouslyMoved);
        row["value"]=original.Value;
        row["direction"]=d;
        row["choices"]=JsonSerializer.SerializeToNode(Editor.Names(original));
        if(LayoutProblem(recipe,Layout(s)) is string initialProblem)row["layoutIssue"]=initialProblem;
        string key=s.Catalog(p),beforeIssue=null,changeIssue=null,returnIssue=null;
        string scope=JsonSerializer.Serialize(new{s.Context,p.Id,p.Key,layout=Layout(s),condition=(string)row["conditional"]});
        var start=rpc(new{op="start",key,scope,before=original.Value,retry=previouslyMoved});
        row["start"]=JsonSerializer.SerializeToNode(start);
        wait(220);
        if(recipe!=null)beforeIssue=Observe(row,key,"before",original.Value,3);
        var active=editor.Locked(s);
        var live=active.Find(p);
        Check(Layout(active).Order().SequenceEqual(Layout(s).Order()),"Layout changed before step.");
        Check(live.Same(original),"Control changed before step.");
        if(stopped())throw new OperationCanceledException();
        bool special=s.Family=="AMP" && p.Kind=="toggle" && p.Side==0 &&
            (s.Page,p.Name) is (("GEQ","Off / On") or ("Extras","Out Boost"));
        bool wheel=special && SwitchRetry(row,s.Page+"|"+p.Name,recipe?.target,
            beforeIssue==null && !previouslyMoved && attempt==2);
        if(special){
            row["editStep"]=wheel?"checked wheel":"switch action";
            if(attempt==2 && !previouslyMoved && !wheel)
                throw new InvalidOperationException("Switch retry skipped. First test or fresh baseline was inconclusive.");
        }
        rpc(new{op="change"});
        string after;
        string[] changedLayout;
        try {
            if(wheel)editor.SwitchWheel(s,live,d,false);
            else editor.Step(live,d);
            wait(420);
            var alt=editor.Locked(s);
            after=alt.Find(p).Value;
            if(recipe!=null)changeIssue=Observe(row,key,"changed",after,
                after==original.Value || beforeIssue!=null?0:attempt==1?2:6);
            Check(after!=original.Value,"No movement exposed by Edit.");
            row["alternate"]=after;
            changedLayout=Layout(alt);
            row["alternateLayout"]=JsonSerializer.SerializeToNode(alt.Items.Where(x=>x.Enabled).Select(x=>x.Key));
            row["alternatePages"]=JsonSerializer.SerializeToNode(alt.Pages.Keys);
        } finally { Undo(s,original,d,wheel); }
        if(recipe!=null)returnIssue=Observe(row,key,"returned",original.Value,
            beforeIssue==null && changeIssue==null?16:0);
        var restored=editor.Locked(s);
        Check(restored.Find(p).Same(original),"Original value changed before independent test.");
        var layout=Layout(restored);
        Check(layout.Order().SequenceEqual(Layout(s).Order()),"Layout changed before independent test.");
        var layoutIssue=LayoutProblem(recipe,layout);
        if(layoutIssue!=null)row["layoutIssue"]=layoutIssue;
        bool write=!stopped() && (string)row["conditional"]=="" && returnIssue==null && layoutIssue==null;
        bool needsUndo=false;
        try {
            var proof=rpc(new{op="probe",key,scope,before=original.Value,after,direction=d,write,layout,changedLayout});
            string cmd=proof.GetProperty("cmd").GetString();
            needsUndo=!string.IsNullOrEmpty(cmd);
            row["probe"]=JsonSerializer.SerializeToNode(proof);
            var candidates=proof.GetProperty("candidates").Deserialize<string[]>();
            string expected=proof.GetProperty("expected").GetString();
            row["expected"]=expected;row["address"]=string.Join(",",candidates);
            if(!needsUndo) {
                bool conflict=candidates.Length==1 && expected!=null && candidates[0]!=expected;
                row["status"]=conflict?"failed":"unresolved";
                row["reason"]=conflict?"Address conflict. Write inhibited.":candidates.Length switch{
                    0=>beforeIssue??changeIssue??returnIssue??"No isolated hardware A-B-A.",
                    1=>layoutIssue??returnIssue??(stopped()?"Stopped before write.":(string)row["conditional"]!=""?
                        "Conditional candidate. No independent write.":"Candidate only. No authorized independent write."),
                    _=>"Multiple possible addresses."};
                return;
            }
            row["encoding"]=cmd.EndsWith(" 7 1")?"toggle 7":Regex.IsMatch(cmd," 2 [01]$")?"packed float32 Boolean":"relative 3/5 one detent";
            // Previous logs show that Edit can lag behind hardware for over
            // three seconds. Wait on that same control without sending a retry.
            wait(480);
            string value=editor.Locked(s).Find(p).Value;
            var response=rpc(new{op="confirm",value});
            if(!response.GetProperty("verified").GetBoolean())
                row["directRead"]=JsonSerializer.SerializeToNode(rpc(new{op="refresh",key,phase="direct"}));
            if(!stopped() && response.TryGetProperty("rounded",out var small) && small.GetBoolean()){
                var livePanel=editor.Locked(s);
                var current=livePanel.Find(p);
                Check(current.Same(original),"Edit changed during Low Cut check.");
                row["firstFine"]=JsonSerializer.SerializeToNode(response);
                row["extension"]=JsonSerializer.SerializeToNode(rpc(new{op="extend",scope,key,value=current.Value,layout=Layout(livePanel)}));
                row["encoding"]="relative 3/5 two confirmed detents";
                wait(480);
                value=editor.Locked(s).Find(p).Value;
                response=rpc(new{op="confirm",value});
                if(!response.GetProperty("verified").GetBoolean())
                    row["extendedRead"]=JsonSerializer.SerializeToNode(rpc(new{op="refresh",key,phase="direct"}));
            }
            int polls=0;
            while(polls<18 && (value==original.Value || !response.GetProperty("verified").GetBoolean())){
                wait(190);polls++;
                value=editor.Locked(s).Find(p).Value;
                response=rpc(new{op="confirm",value});
            }
            row["feedbackPolls"]=polls;
            row["directValue"]=value;
            row["response"]=JsonSerializer.SerializeToNode(response);
            bool match=value!=original.Value && response.GetProperty("verified").GetBoolean() &&
                (value==after || (p.Kind is "knob" or "number" or "range" && SameDirection(original.Value,after,value)));
            row["status"]=match?"verified":"failed";
            row["reason"]=match?"Matching independent Edit and hardware feedback.":
                value==original.Value?"Edit did not show the independent change.":
                !response.GetProperty("verified").GetBoolean()?"Missing matching hardware action and display readback.":
                "Independent change was inconsistent with the Edit step.";
        } catch {
            if(row["probe"]==null)Unsafe=true;
            throw;
        } finally {
            if(needsUndo) {
                try {
                    var now=editor.Locked(s);
                    var actual=now.Find(p);
                    var reverse=rpc(new{op="reverse",scope,key,value=actual.Value,layout=Layout(now)});
                    row["reverse"]=JsonSerializer.SerializeToNode(reverse);
                    wait(410);
                    if(reverse.TryGetProperty("middle",out var mid) && mid.GetBoolean()){
                        var half=rpc(new{op="middle"});
                        if(!half.GetProperty("verified").GetBoolean())
                            row["midRead"]=JsonSerializer.SerializeToNode(rpc(new{op="refresh",key,phase="middle"}));
                        for(int i=0;i<18;i++){
                            if(editor.Locked(s).Find(p).Same(original) && half.GetProperty("verified").GetBoolean())break;
                            wait(190);half=rpc(new{op="middle"});
                        }
                        row["midRestore"]=JsonSerializer.SerializeToNode(half);
                        var panel=editor.Locked(s);
                        var check=panel.Find(p);
                        Check(check.Same(original) && half.GetProperty("verified").GetBoolean(),"Unconfirmed Low Cut midpoint.");
                        row["finalReverse"]=JsonSerializer.SerializeToNode(rpc(new{op="finishReverse",scope,key,value=check.Value,layout=Layout(panel)}));
                        wait(410);
                    }
                    var confirmation=rpc(new{op="restored"});
                    if(!confirmation.GetProperty("verified").GetBoolean())
                        row["restoreRead"]=JsonSerializer.SerializeToNode(rpc(new{op="refresh",key,phase="restored"}));
                    for(int i=0;i<18;i++){
                        if(editor.Locked(s).Find(original).Same(original) && confirmation.GetProperty("verified").GetBoolean())break;
                        wait(190);confirmation=rpc(new{op="restored"});
                    }
                    wait(190);confirmation=rpc(new{op="restored"});
                    row["restored"]=JsonSerializer.SerializeToNode(confirmation);
                    Check(confirmation.GetProperty("verified").GetBoolean(),"No physical confirmation of original value.");
                    var final=editor.Locked(s);
                    Check(final.Find(p).Same(original) && Layout(final).Order().SequenceEqual(layout.Order()),
                        "Late movement or layout change after independent test.");
                } catch { Unsafe=true;throw; }
            }
        }
    }
}
