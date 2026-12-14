using System.Text.Json;
using static Guard;

// One mapper session. Only the approved command generator can produce a write.
// The caller supplies Edit identities and phase boundaries, never a packet.
sealed class ProbeTraffic(IReadOnlyDictionary<string,Recipe> catalog,Action<string,byte[]> send)
{
    string key,scope,before;
    Recipe recipe;
    int direction,action,reverseAction;
    long begin,change,undo,test,restoration,carryUntil;
    string[] layout,changedLayout;
    Cycle cycle;
    Sample carry,halfway,switchBaseline;
    Sample Initial=>switchBaseline??cycle.initial;
    static bool AmpKey(string key,string suffix){
        var parts=key.Split('|');
        return parts.Length==6 && parts[0]=="AMP" && !string.IsNullOrWhiteSpace(parts[1]) &&
            key=="AMP|"+parts[1]+"|"+suffix;
    }
    // These are already mapped in the shipped AMP catalog. This path
    // validates the stored Boolean command, never infers a new address.
    internal static bool AmpSwitch(Recipe r){
        if(r==null || r.min!=0 || r.max!=1 || r.unit!="enum")return false;
        int a=r.target switch{
            "58/133" when AmpKey(r.key,"GEQ|Off / On|toggle|0")=>133,
            "58/150" when AmpKey(r.key,"Extras|Out Boost|toggle|0")=>150,
            _=>0};
        return a!=0 && r.plus==$"DIRECT 58 {a} 2 1" && r.minus==$"DIRECT 58 {a} 2 0";
    }
    // Both individual Cab Low Cuts returned raw 64 while still showing 20.0 Hz.
    // A second single step is permitted only on that exact path, never on timeout.
    bool BelowDisplay(Sample s) => halfway==null && action==3 && direction==1 &&
        ((recipe.target=="62/53" && AmpKey(recipe.key,"Cab|Low Cut|knob|1")) ||
         (recipe.target=="62/54" && AmpKey(recipe.key,"Cab|Low Cut|knob|2"))) &&
        recipe.min==20 && recipe.max==200 && recipe.unit=="hz" && recipe.plus=="DIRECT "+recipe.target.Replace('/',' ')+" 3 1" &&
        recipe.minus=="DIRECT "+recipe.target.Replace('/',' ')+" 5 1" &&
        cycle.initial.raw==0 && cycle.initial.State=="20.0hz" && cycle.changed.raw==640 &&
        s.raw==64 && s.State==cycle.initial.State;
    readonly HashSet<string> reads=new();
    enum Stage { Idle, Baseline, Moving, Undo, Observed, Direct, ReturningHalf, Restoring }
    Stage stage;

    static int ActionCode(string cmd)=>int.Parse(cmd.Split(' ')[3],Inv);
    void Write(string cmd)
    {
        Check(Wire.Run(cmd,bytes=>{Check(Wire.Frame(bytes),"Bad probe command.");send(cmd,bytes);}),"Invalid test command.");
    }
    internal static bool Reply(Sample[] hits,int expected,out Sample value)
    {
        value=Sample.End(hits);
        if(value==null || hits.Count(s=>!s.Display)!=1)return false;
        var ack=hits.Single(s=>!s.Display);
        return ack.frame.action==expected && ack.index<hits[^1].index && hits.Where(s=>s.index>ack.index).All(ack.Same);
    }
    public object Handle(JsonElement q,IEnumerable<Sample> history,long now)
    {
        string Get(string name)=>q.GetProperty(name).GetString();
        string op=Get("op");
        Sample[] Since(long boundary)=>history.Where(x=>x.index>boundary && x.Address==recipe.target).ToArray();
        if(op=="start"){
            Check(stage is not (Stage.Direct or Stage.ReturningHalf),"Independent probe still active.");
            string next=Get("key"),context=Get("scope"),initial=Get("before");
            bool retained=stage==Stage.Observed && carry!=null && next==key && context==scope && before==initial &&
                q.GetProperty("retry").GetBoolean() && Environment.TickCount64<=carryUntil &&
                history.Any(x=>x.index==carry.index) &&
                !history.Any(x=>x.index>carry.index && x.Address==carry.Address && (!x.Display || !x.Same(carry)));
            begin=retained?carry.index-1:now;
            carry=halfway=switchBaseline=null;cycle=null;reads.Clear();
            change=undo=test=restoration=0;
            key=next;scope=context;before=initial;
            catalog.TryGetValue(key,out recipe);
            stage=Stage.Baseline;
            return new{ok=true,seq=now,begin,key,retained};
        }
        if(op=="change"){
            Check(stage==Stage.Baseline,"Unexpected change marker.");
            change=now;stage=Stage.Moving;return new{ok=true,seq=now,key};
        }
        if(op=="undo"){
            Check(stage==Stage.Moving,"Unexpected Edit restoration.");
            undo=now;stage=Stage.Undo;return new{ok=true,seq=now,key};
        }
        if(op=="observe" || op=="refresh"){
            Check(recipe!=null && key==Get("key"),"Unknown or stale readback target.");
            string phase=Get("phase");
            long boundary=(stage,phase) switch{
                (Stage.Baseline,"before")=>begin,(Stage.Moving,"changed")=>change,(Stage.Undo,"returned")=>undo,
                (Stage.Direct,"direct")=>test,(Stage.ReturningHalf,"middle")=>restoration,(Stage.Restoring,"restored")=>restoration,
                _=>throw new InvalidOperationException("Wrong readback phase.")};
            var samples=history.Reverse().TakeWhile(x=>x.index>boundary).ToArray();
            if(op=="observe")return PhaseReading.Read(samples.Select(x=>new Observation(x.index,x.frame)).ToArray(),recipe.target,boundary);
            Check(phase is "before" or "direct" or "middle" or "restored","Read disabled while stepping Edit.");
            var request=DisplayRead.Request(recipe);
            var latest=samples.FirstOrDefault(s=>s.Address==recipe.target);
            bool sent=request!=null && reads.Add(phase) && (phase=="before" ? latest==null : latest?.Display!=true);
            if(sent)send("display "+phase,request);
            return new{key,phase,seq=now,sent};
        }
        if(op=="ampSwitch"){
            Check(stage==Stage.Baseline && AmpSwitch(recipe) && recipe.key==key &&
                key==Get("key") && scope==Get("scope") && before==Get("before") &&
                Get("condition")=="" && q.GetProperty("write").GetBoolean(),
                "Unapproved AMP switch context.");
            layout=q.GetProperty("layout").Deserialize<string[]>();
            var recent=Since(begin);
            var baseline=Sample.End(recent);
            if(baseline==null || !baseline.Shows(before) || baseline.State is not ("on" or "off") ||
               !recent.All(x=>x.Display && x.Same(baseline))){
                stage=Stage.Observed;
                return new{key,cmd=(string)null,expected=recipe.target,method="catalog-switch",
                    reason="Missing or conflicting AMP switch baseline. No write sent."};
            }
            direction=baseline.State=="on"?-1:1;
            string cmd=Evidence.Authorize(recipe,layout,[baseline.Address],direction,before);
            Check(cmd!=null && direction==q.GetProperty("direction").GetInt32(),"Unapproved AMP switch direction or layout.");
            switchBaseline=baseline;
            test=now;action=2;stage=Stage.Direct;
            Write(cmd);
            return new{key,cmd,expected=recipe.target,baseline,begin,test,method="catalog-switch"};
        }
        if(op=="probe"){
            Check(stage==Stage.Undo && Get("key")==key && Get("before")==before && scope==Get("scope"),
                "Probe no longer owns this control.");
            var hits=Cycle.Find(history,begin,change,undo,before,Get("after"));
            var candidates=hits.Where(x=>x.Complete).Select(x=>x.address).ToArray();
            cycle=hits.Length==1?hits[0]:null;
            direction=q.GetProperty("direction").GetInt32();
            layout=q.GetProperty("layout").Deserialize<string[]>();
            changedLayout=q.GetProperty("changedLayout").Deserialize<string[]>();
            string cmd=null;
            stage=Stage.Observed;
            if(cycle!=null && !cycle.Complete){
                carry=cycle.returned;carryUntil=Environment.TickCount64+3500;
            }
            if(cycle!=null && cycle.Supports(direction,recipe) && q.GetProperty("write").GetBoolean())
                cmd=Evidence.Authorize(recipe,layout,candidates,direction,before);
            if(cmd!=null){
                Check(Since(undo).LastOrDefault()?.Same(cycle.returned)==true,"Stale hardware baseline.");
                test=now;action=ActionCode(cmd);stage=Stage.Direct;
                Write(cmd);
            }
            return new{ok=true,key,cmd,candidates,expected=recipe?.target,observed=hits.Take(8).ToArray(),begin,change,undo,test};
        }
        Check((cycle!=null || switchBaseline!=null) && recipe!=null && stage is Stage.Direct or Stage.ReturningHalf or Stage.Restoring,"No active independent probe.");
        if(op=="confirm"){
            Check(stage==Stage.Direct,"Independent probe already ended.");
            var samples=Since(test);
            bool reply=Reply(samples,action,out var value);
            bool verified=reply && value.Different(Initial) && value.Shows(Get("value")) &&
                (halfway==null || value.raw==128) &&
                (switchBaseline==null || value.State==(direction>0?"on":"off"));
            bool rounded=reply && BelowDisplay(value) && value.Shows(Get("value"));
            return new{ok=true,verified,rounded,samples=samples.TakeLast(12)};
        }
        if(op=="extend"){
            Check(stage==Stage.Direct && Get("key")==key && Get("scope")==scope &&
                q.GetProperty("layout").Deserialize<string[]>().Order().SequenceEqual(layout.Order()),
                "Context changed at the display boundary.");
            Check(Reply(Since(test),action,out var mid) && BelowDisplay(mid) && mid.Shows(Get("value")),
                "No exact first Low Cut step.");
            string cmd=Evidence.Authorize(recipe,layout,[cycle.address],direction,mid.State);
            Check(cmd!=null,"No approved fine step.");
            halfway=mid;test=now;Write(cmd);
            return new{cmd,test,mid};
        }
        if(op=="reverse"){
            Check(stage==Stage.Direct && Get("scope")==scope && Get("key")==key,
                "Target changed before restoration.");
            // A mute can reveal additional controls. Accept that dependent layout
            // only for the same switch and the actual state observed through Edit.
            var expectedLayout=switchBaseline==null && action is 2 or 7 && cycle.changed.Shows(Get("value"))?changedLayout:layout;
            Check(q.GetProperty("layout").Deserialize<string[]>().Order().SequenceEqual(expectedLayout.Order()),
                "Different control layout before restoration.");
            var samples=Since(test);
            Check(Reply(samples,action,out var state),"Missing or conflicting direct response. Cannot safely reverse.");
            Check(state.Shows(Get("value")) || Initial.Shows(Get("value")),"Unrelated Edit value before reversal.");
            // A direct fine detent and an Edit wheel step are different sizes.
            // Never reverse an independent detent by scrolling the editor.
            bool unchanged=state.Same(Initial);
            stage=Stage.Restoring;
            restoration=unchanged?test:now;
            reverseAction=action;
            string cmd=null;
            if(!unchanged){
                if(action is 3 or 5){
                    if(halfway!=null){
                        Check(state.raw==128 || state.Same(halfway),"Unexpected second Low Cut response.");
                        if(state.raw==128)stage=Stage.ReturningHalf;
                    }
                    int delta=state.raw-cycle.initial.raw;
                    Check(Math.Sign(delta)==direction && Math.Abs(delta)<=Math.Abs(cycle.changed.raw-cycle.initial.raw),
                        "Unconfirmed detent size or direction.");
                } else if(switchBaseline!=null) {
                    Check(state.State==(direction>0?"on":"off"),"Unexpected switch reply.");
                } else Check(state.Same(cycle.changed),"Switch state differs from the measured step.");
                cmd=Evidence.Authorize(recipe,layout,[Initial.Address],-direction,state.State);
                Check(cmd!=null,"No approved reverse command.");
                reverseAction=ActionCode(cmd);
                Write(cmd);
            }
            return new{key,cmd,unchanged,restoration,middle=stage==Stage.ReturningHalf};
        }
        if(op is "middle" or "finishReverse"){
            Check(stage==Stage.ReturningHalf && halfway!=null,"No intermediate restore.");
            var samples=Since(restoration);
            bool verified=Reply(samples,reverseAction,out var state) && state.Same(halfway);
            if(op=="middle")return new{verified,samples=samples.TakeLast(12)};
            Check(verified && state.Shows(Get("value")) && key==Get("key") && scope==Get("scope") &&
                q.GetProperty("layout").Deserialize<string[]>().Order().SequenceEqual(layout.Order()),
                "Low Cut midpoint not confirmed. Reload the scratch preset.");
            string cmd=Evidence.Authorize(recipe,layout,[cycle.address],-direction,state.State);
            Check(cmd!=null,"No reverse command.");
            stage=Stage.Restoring;restoration=now;Write(cmd);
            return new{cmd,restoration};
        }
        if(op=="restored"){
            Check(stage==Stage.Restoring,"Missing reversal.");
            var samples=Since(restoration);
            bool verified=Reply(samples,reverseAction,out var value) && value.Same(Initial);
            return new{ok=true,verified,samples=samples.TakeLast(12)};
        }
        throw new InvalidOperationException("Unknown operation.");
    }
}
