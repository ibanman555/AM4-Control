// MIDI input sees hardware responses. It is not a copy of Edit's output.
// An observed A-B-A is a candidate. It cannot authorize an arbitrary write.
internal record Observation(long index,Wire.Display frame);
internal record Recipe(string key,string target,string plus,string minus,string[] layout,double? min=null,double? max=null,string unit=null,System.Text.Json.JsonElement? options=null);
internal static class Evidence
{
    public static string Normalize(string text){
        var t=(text??"").Replace(" ","").Replace(',','.').Replace('−','-').ToLowerInvariant();
        return t switch{"true" or "bypassed"=>"on","false" or "active" or "engaged"=>"off",_=>t};
    }
    public static string Key(Wire.Display f)=>f.block+"/"+f.address;
    public static string[] Candidates(Observation[] frames,long start,long change,long undo,string before,string after)
    {
        string a=Normalize(before),b=Normalize(after);
        if(a==""||b==""||a==b||start>=change||change>=undo)return Array.Empty<string>();
        return frames.Where(x=>x.index>start && Wire.Blocks.Contains(x.frame.block) && x.frame.address<1024)
            .GroupBy(x=>Key(x.frame)).Where(g=>{
                var x=g.LastOrDefault(r=>r.index<=change)?.frame;
                var y=g.LastOrDefault(r=>r.index>change&&r.index<=undo)?.frame;
                var z=g.LastOrDefault(r=>r.index>undo)?.frame;
                return x!=null&&y!=null&&z!=null&&Normalize(x.caption)==a&&Normalize(y.caption)==b&&Normalize(z.caption)==a
                    &&x.value!=y.value&&x.value==z.value;
            }).Select(g=>g.Key).ToArray();
    }
    public static string Authorize(Recipe r,string[] layout,string[] candidates,int direction,string before){
        if(r==null||layout==null||!layout.Order().SequenceEqual(r.layout.Order())||
           candidates.Length!=1||candidates[0]!=r.target||Math.Abs(direction)!=1)return null;
        string cmd=direction==1?r.plus:r.minus;
        string[] v=cmd.Split(' ');
        if(v.Length!=5||v[0]!="DIRECT"||v[1]+"/"+v[2]!=r.target)return null;
        string mode=v[3],count=v[4];
        if(mode=="7"&&(v[2]!="3"||count!="1"||!r.key.Contains("|Bypass|")))return null;
        if(mode is "7" or "2"){
            if(Normalize(before)!=(direction>0?"off":"on"))return null;
            if(mode=="2"&&count!=(direction>0?"1":"0"))return null;
        }else if(mode!=(direction>0?"3":"5")||count!="1")return null;
        return cmd;
    }
    public static bool Confirm(Observation[] all,long start,string target,string caption,int action){
        var at=all.Where(x=>x.index>start&&Key(x.frame)==target).ToArray();
        if(at.Length==0)return false;
        var last=at[^1].frame;
        if(last.action!=13||Normalize(last.caption)!=Normalize(caption))return false;
        return action==0||at.Any(x=>x.frame.action==action&&x.frame.value==last.value&&Normalize(x.frame.caption)==Normalize(caption));
    }
}
