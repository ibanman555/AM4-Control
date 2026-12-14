using System.Buffers.Binary;
using System.Text;

// Desktop mapper only. The ordinary Direct Test engine still has its own
// narrower reply filter. Edit wheel actions 4 and 6 have the same 40-byte
// display payload as a detent, but never count as a detent acknowledgement.
record Sample(long index,Wire.Display frame,int raw,int bits)
{
    public string Address=>Evidence.Key(frame);
    public static Sample Decode(long seq,byte[] bytes)
    {
        if(bytes.Length!=64 || !Wire.Frame(bytes) || bytes[11]!=0 || bytes[12]!=0 || bytes[13]!=0 ||
           Wire.Word(bytes,14)!=40 || bytes[10] is not (2 or 3 or 4 or 5 or 6 or 7 or 13))return null;
        Span<byte> data=stackalloc byte[40];
        int n=0,a=0,count=0;
        foreach(byte b in bytes.AsSpan(16,46)){
            a=a<<7|b;count+=7;
            if(count>=8){count-=8;data[n++]=(byte)(a>>count);}
        }
        int raw=BinaryPrimitives.ReadUInt16LittleEndian(data);
        int bits=BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        if(raw==65535 || !float.IsFinite(BitConverter.Int32BitsToSingle(bits)))return null;
        var caption=data[8..];
        int end=caption.IndexOf((byte)0);
        var f=new Wire.Display(Wire.Word(bytes,6),Wire.Word(bytes,8),bytes[10],(raw*1000+32767)/65534,
            Encoding.UTF8.GetString(end<0?caption:caption[..end]).Trim());
        return new(seq,f,raw,bits);
    }
    public static string Caption(string target,string text)
    {
        string v=Evidence.Normalize(text);
        return target is "62/22" or "62/23" ? v switch{"mute"=>"on","--"=>"off",_=>v} : v;
    }
    public string State=>Caption(Address,frame.caption);
    public bool Consistent=>State switch{"on"=>bits==0x3f800000,"off"=>bits==0,_=>State!=""};
    public bool Shows(string value)=>Consistent && State==Caption(Address,value);
    public bool Same(Sample b)=>b!=null && Address==b.Address && Consistent && b.Consistent &&
        raw==b.raw && State==b.State && (State is not ("on" or "off") || bits==b.bits);
    public bool Different(Sample b)=>b!=null && Address==b.Address && Consistent && b.Consistent &&
        State!=b.State && (raw!=b.raw || (State is "on" or "off" && b.State is "on" or "off" && bits!=b.bits));
    public bool Display=>frame.action==13;

    // Each phase must end with a display. If Edit sent a wheel or toggle
    // command, reject a conflicting echo even when there is a later caption.
    public static Sample End(IEnumerable<Sample> items)
    {
        var group=items.ToArray();
        if(group.Length==0 || !group[^1].Display || !group[^1].Consistent)return null;
        var writes=group.Where(s=>!s.Display).ToArray();
        return writes.Length==0 || (writes.Length==1 && writes[0].Same(group[^1])) ? group[^1] : null;
    }
}

record Cycle(string address,Sample initial,Sample changed,Sample returned,Sample step,Sample reverse)
{
    public bool Complete=>initial!=null && initial.Same(returned);
    public static Cycle[] Find(IEnumerable<Sample> frames,long begin,long change,long undo,string a,string b)
    {
        if(begin<0 || begin>change || change>=undo || string.IsNullOrWhiteSpace(a) ||
           string.IsNullOrWhiteSpace(b) || Evidence.Normalize(a)==Evidence.Normalize(b))return [];
        var hits=new List<Cycle>();
        foreach(var group in frames.Where(x=>x.index>begin && x.frame.address<1024 && Wire.Blocks.Contains(x.frame.block))
            .GroupBy(x=>x.Address)){
            var before=group.Where(x=>x.index<=change).ToArray();
            var during=group.Where(x=>x.index>change && x.index<=undo).ToArray();
            var after=group.Where(x=>x.index>undo).ToArray();
            var y=Sample.End(during);var z=Sample.End(after);
            if(y==null || z==null || !y.Shows(b) || !z.Shows(a) || !y.Different(z))continue;
            var x=Sample.End(before);
            if(before.Length>0 && (x==null || !x.Same(z)))continue;
            var step=during.SingleOrDefault(s=>!s.Display);
            var reverse=after.SingleOrDefault(s=>!s.Display);
            if((step==null)!=(reverse==null))continue;
            if(step!=null && (step.frame.action,reverse.frame.action) is not
                ((4,6) or (6,4) or (7,7) or (2,2) or (3,5) or (5,3)))continue;
            // Without A we can retain the pair for a same-control retry, never a write.
            if(x!=null || step!=null)hits.Add(new(group.Key,x,y,z,step,reverse));
        }
        return hits.ToArray();
    }
    public bool Supports(int d,Recipe recipe)
    {
        if(!Complete || recipe==null || address!=recipe.target || Math.Abs(d)!=1)return false;
        if(step==null)return true;
        return step.frame.action switch {
            4 or 3=>d>0, 6 or 5=>d<0,
            7=>initial.State is "on" or "off" && (d>0?changed.State=="on":changed.State=="off"),
            2=>true, _=>false};
    }
}
