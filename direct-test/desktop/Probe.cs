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
sealed class Probe(IProbeUI editor,Func<object,JsonElement> rpc,Action<int> wait,Func<bool> stopped)
{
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
    public void Run(View s,Knob p,JsonObject row,int attempt)
    {
        var original=editor.Locked(s).Find(p);
        int d=Evidence.Normalize(original.Value)=="on" ||
            (original.Raw.HasValue && original.Raw>=original.Max)?-1:1;
        if(attempt==2 && p.Kind!="toggle")d=-d;
        row["value"]=original.Value;
        row["direction"]=d;
        row["choices"]=JsonSerializer.SerializeToNode(Editor.Names(original));
        rpc(new{op="start"});wait(450);
        var live=editor.Locked(s).Find(p);
        Check(live.Same(original),"Control changed before step.");
        if(stopped())throw new OperationCanceledException();
        rpc(new{op="change"});
        string after;
        try {
            editor.Step(live,d);wait(420);
            var alt=editor.Locked(s);
            after=alt.Find(p).Value;
            Check(after!=original.Value,"No movement exposed by Edit.");
            row["alternate"]=after;
            row["alternateLayout"]=JsonSerializer.SerializeToNode(alt.Items.Where(x=>x.Enabled).Select(x=>x.Key));
            row["alternatePages"]=JsonSerializer.SerializeToNode(alt.Pages.Keys);
        } finally { Undo(s,original,d,false); }
        var restored=editor.Locked(s);
        Check(restored.Find(p).Same(original),"Original value changed before independent test.");
        bool write=!stopped() && (string)row["conditional"]=="";
        bool needsUndo=true;
        try {
            var proof=rpc(new{op="probe",key=s.Catalog(p),before=original.Value,after,direction=d,write,
                layout=restored.Items.Select(x=>x.Layout).ToArray()});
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
                    0=>"No isolated hardware A-B-A.",1=>"Candidate only. No authorized independent write.",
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
            row["reason"]=match?"Matching independent Edit and hardware feedback.":"Direct command did not match both readbacks.";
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
