using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class DirectDial
{
    readonly Action<byte[]> send;
    readonly HashSet<(int block,int param,int action)> edits = new();
    long learnUntil = -1;
    // Preserve replies to Edit's own simultaneous changes in wire order.
    readonly Dictionary<(int,int,int),Queue<(long time,bool local)>> replies = new();
    public DirectDial(Action<byte[]> send) { this.send=send; }

    static byte Checksum(byte[] frame)
    {
        int v=0;
        for (int i=0;i<frame.Length-2;i++) v^=frame[i];
        return (byte)(v&127);
    }
    void Track((int,int,int) key,long now,bool local)
    {
        if (!replies.TryGetValue(key,out var q)) replies[key]=q=new();
        while (q.Count>0 && now-q.Peek().time>1000) q.Dequeue();
        q.Enqueue((now,local));
    }
    public bool Observe(bool hardware,byte[] f,long now)
    {
        if (f.Length<18 || f[0]!=240 || f[1]!=0 || f[2]!=1 || f[3]!=116 || f[4]!=21 || f[5]!=1
            || f[^1]!=247 || f[^2]!=Checksum(f) || f[11]!=0 || f[12]!=0 || f[13]!=0) return false;
        int block=f[6]+128*f[7], param=f[8]+128*f[9], action=f[10];
        if (action<1 || action>7) return false;
        var key=(block,param,action);
        if (!hardware)
        {
            if (now<=learnUntil) edits.Add(key);
            Track(key,now,false);
        }
        else if (replies.TryGetValue(key,out var q))
        {
            while(q.Count>0 && now-q.Peek().time>1000) q.Dequeue();
            if (q.Count>0) return q.Dequeue().local;
        }
        return false;
    }
    public string Command(string line,long now)
    {
        if (line=="LEARN START") { edits.Clear(); learnUntil=now+30000; return "LEARN READY"; }
        if (line=="LEARN END")
        {
            bool valid=now<=learnUntil && edits.Count==1;
            learnUntil=-1;
            if (!valid) return "LEARN RETRY";
            var e=edits.Single();
            return $"LEARN FOUND {e.block} {e.param} {e.action}";
        }
        var fields=line.Split(' ');
        if (fields.Length!=5 || fields[0]!="DIRECT" || !int.TryParse(fields[1],out int block)
            || !int.TryParse(fields[2],out int param) || !int.TryParse(fields[3],out int action)
            || !int.TryParse(fields[4],out int count) || block<1 || block>16383 || param<0 || param>16383
            || (action!=2 && action!=3 && action!=5 && action!=7) || (action==2 ? count<0 || count>1 : count<1 || count>127) || (action==7 && count!=1)) return "DIRECT ERROR";
        byte[] f={240,0,1,116,21,1,(byte)(block&127),(byte)(block>>7),(byte)(param&127),(byte)(param>>7),(byte)action,0,0,0,0,0,0,247};
        if (action==2)
        {
            // MIDI-packed little-endian float32 0.0 or 1.0.
            Array.Resize(ref f,23);
            f[14]=4; f[16]=0; f[17]=0; f[18]=(byte)(count*16); f[19]=(byte)(count*3); f[20]=(byte)(count*120); f[22]=247;
            count=1;
        }
        f[^2]=Checksum(f);
        for(int i=0;i<count;i++) { Track((block,param,action),now,true); send(f); }
        return "DIRECT SENT";
    }
    public static void Test()
    {
        var sent=new List<byte[]>();
        var dial=new DirectDial(sent.Add);
        dial.Command("DIRECT 146 145 3 2",0);
        var f=sent.First();
        if(sent.Count!=2 || f[6]!=18 || f[7]!=1 || f[8]!=17 || f[9]!=1 || f[10]!=3 || f.Length!=18)
            throw new Exception("Direct high-septet nudge");
        dial.Command("DIRECT 58 46 2 1",1);
        if (!sent.Last().Skip(16).Take(5).SequenceEqual(new byte[]{0,0,16,3,120})) throw new Exception("Switch on");
        dial.Command("DIRECT 58 46 2 0",2);
        if (sent.Last().Skip(16).Take(5).Any(b=>b!=0)) throw new Exception("Switch off");
        dial.Command("LEARN START",3);
        dial.Observe(false,sent.Last(),4);
        if (dial.Command("LEARN END",5)!="LEARN FOUND 58 46 2") throw new Exception("Learn isolated control");
        dial.Command("LEARN START",6);
        dial.Observe(false,sent.Last(),7);
        dial.Observe(false,f,8);
        if (dial.Command("LEARN END",9)!="LEARN RETRY") throw new Exception("Ambiguous learn");
    }

}
