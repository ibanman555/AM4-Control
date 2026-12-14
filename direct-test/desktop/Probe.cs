using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Guard;

interface IProbeUI
{
    View Locked(View s);
    void Step(Knob p,int direction,Knob restore=null);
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
        && Evidence.Normalize(latest.frame.caption)==Evidence.Normalize(value);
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
            if(issue==null || extra>=retries || stopped()){
                row[phase+"Midi"]=JsonSerializer.SerializeToNode(new{sample,extraWaitMs=160*extra,issue});
                return issue;
            }
            wait(160);
            extra++;
        }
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
    public void Restore(View s,Knob original,int d)
    {
        try {
            var now=editor.Locked(s).Find(original);
            if(!now.Same(original)){
                editor.Step(now,-d,original);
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
    void Undo(View s,Knob original,int d,bool direct)
    {
        try {
            try {rpc(new{op="undo"});}
            finally {Restore(s,original,d);}
            wait(direct?410:370);
            Check(editor.Locked(s).Find(original).Same(original),"Delayed movement after restoration.");
        } catch { Unsafe=true;throw; }
    }
    public void Run(View s,Knob p,JsonObject row,int attempt,Recipe recipe=null)
    {
        var original=editor.Locked(s).Find(p);
        int d=Evidence.Normalize(original.Value)=="on" ||
            (original.Raw.HasValue && original.Raw>=original.Max)?-1:1;
        if(attempt==2 && p.Kind!="toggle")d=-d;
        row["value"]=original.Value;
        row["direction"]=d;
        row["choices"]=JsonSerializer.SerializeToNode(Editor.Names(original));
        string key=s.Catalog(p),beforeIssue=null,changeIssue=null,returnIssue=null;
        rpc(new{op="start"});wait(450);
        // A quiet period in Edit can be longer than the original 450 ms.
        // Wait for actual replies, never make the previous phase count.
        if(recipe!=null)beforeIssue=Observe(row,key,"before",original.Value,attempt==1?3:18);
        var live=editor.Locked(s).Find(p);
        Check(live.Same(original),"Control changed before step.");
        if(stopped())throw new OperationCanceledException();
        rpc(new{op="change"});
        string after;
        try {
            editor.Step(live,d);wait(420);
            var alt=editor.Locked(s);
            after=alt.Find(p).Value;
            if(recipe!=null)changeIssue=Observe(row,key,"changed",after,
                after==original.Value || beforeIssue!=null?0:attempt==1?2:6);
            Check(after!=original.Value,"No movement exposed by Edit.");
            row["alternate"]=after;
            row["alternateLayout"]=JsonSerializer.SerializeToNode(alt.Items.Where(x=>x.Enabled).Select(x=>x.Key));
            row["alternatePages"]=JsonSerializer.SerializeToNode(alt.Pages.Keys);
        } finally { Undo(s,original,d,false); }
        if(recipe!=null)returnIssue=Observe(row,key,"returned",original.Value,
            beforeIssue==null && changeIssue==null?16:0);
        var restored=editor.Locked(s);
        Check(restored.Find(p).Same(original),"Original value changed before independent test.");
        var layout=restored.Items.Select(x=>x.Layout).ToArray();
        var layoutIssue=LayoutProblem(recipe,layout);
        if(layoutIssue!=null)row["layoutIssue"]=layoutIssue;
        bool write=!stopped() && (string)row["conditional"]=="" && returnIssue==null && layoutIssue==null;
        bool needsUndo=true;
        try {
            var proof=rpc(new{op="probe",key,before=original.Value,after,direction=d,write,layout});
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
                    Undo(s,original,d,true);
                    var confirmation=rpc(new{op="restored"});
                    row["restored"]=JsonSerializer.SerializeToNode(confirmation);
                    Check(confirmation.GetProperty("verified").GetBoolean(),"No physical confirmation of original value.");
                    Check(editor.Locked(s).Find(p).Same(original),"Late movement after independent test.");
                } catch { Unsafe=true;throw; }
            }
        }
    }
}
