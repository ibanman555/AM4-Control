using System;
using System.Linq;
using System.Collections.Generic;

// State belongs to one connected route. Time is in monotonic milliseconds.
internal sealed class Gain
{
    readonly Action<byte[]> send, ring;
    readonly byte[] header = {240,0,1,116,21,1,58,0,11,0};
    int value, pending, direction, streak, lastRing = -1, acks;
    long lastTurn = -1000, expires;
    bool seeded, reading;
    long lastProbe = -5000;
    bool displayKnown, probeOutstanding;
    // Gain read responses carry no transaction ID. Track both request sources
    // in wire order under the route lock so Edit receives its own responses.
    readonly Queue<(bool local, long time)> reads = new();
    void ExpireReads(long now)
    {
        while (reads.Count > 0 && now - reads.Peek().time >= 1500) reads.Dequeue();
    }
    void ReadGain(long now)
    {
        ExpireReads(now);
        reads.Enqueue((true, now));
        send(Frame(14,0,Array.Empty<byte>()));
    }
    public int? DeckInput(int ticks, long now)
    {
        byte[] cc = {176, 4, ticks > 0 ? (byte)127 : (byte)1};
        for (int i = 0; i < Math.Abs(ticks); i++) Turn(cc, now);
        if (ticks == 0 && now-lastTurn >= 250 && now-lastProbe >= 1500)
        {
            lastProbe = now;
            probeOutstanding = true;
            ReadGain(now);
        }
        return displayKnown ? value : (int?)null;
    }
    public Gain(Action<byte[]> send, Action<byte[]> ring, int parameter = 11)
    {
        header[8] = (byte)(parameter & 127);
        header[9] = (byte)(parameter >> 7);
        this.send = send;
        this.ring = ring;
    }

    byte[] Frame(byte action, byte size, byte[] payload)
    {
        var frame = header.Concat(new byte[]{action,0,0,0,size,0}).Concat(payload).Concat(new byte[]{0,247}).ToArray();
        int checksum = 0;
        for (int i=0; i<frame.Length-2; i++) checksum ^= frame[i];
        frame[frame.Length-2] = (byte)(checksum & 127);
        return frame;
    }
    static uint Unpack(byte[] frame)
    {
        return (uint)((frame[16]<<1 | frame[17]>>6)
            | ((frame[17]&63)<<2 | frame[18]>>5)<<8
            | ((frame[18]&31)<<3 | frame[19]>>4)<<16
            | ((frame[19]&15)<<4 | frame[20]>>3)<<24);
    }
    void Display()
    {
        displayKnown = true;
        int level = (value*127+500)/1000;
        if (level == lastRing) return;
        ring(new byte[]{176,72,(byte)level});
        lastRing = level;
    }
    void Write(int delta,long now)
    {
        value = Math.Min(1000,Math.Max(0,value+delta));
        byte[] f = BitConverter.GetBytes(value/1000f);
        byte[] packed = {(byte)(f[0]>>1),(byte)(((f[0]&1)<<6)|(f[1]>>2)),
            (byte)(((f[1]&3)<<5)|(f[2]>>3)),(byte)(((f[2]&7)<<4)|(f[3]>>4)),(byte)((f[3]&15)<<3)};
        if (now >= expires) acks = 0;
        acks++;
        expires = now+75;
        send(Frame(2,4,packed));
        Display();
    }
    public void SetAbsolute(int target, long now)
    {
        if ((uint)target > 1000) throw new ArgumentOutOfRangeException(nameof(target));
        pending = direction = streak = 0;
        reading = probeOutstanding = false;
        seeded = true;
        lastTurn = now;
        Write(target - value, now);
    }
    public void Turn(byte[] cc,long now)
    {
        if (cc.Length!=3 || cc[0]!=176 || cc[1]!=4 || (cc[2]!=127 && cc[2]!=1)) return;
        int sign = cc[2]==127 ? 1 : -1;
        probeOutstanding = false;
        if (now-lastTurn >= 110) { seeded=false; reading=false; pending=0; streak=0; }
        if (direction!=sign) streak=0;
        direction=sign; lastTurn=now; streak=Math.Min(20,streak+1);
        int delta = sign*(streak>=12?20:streak>=8?10:streak>=5?5:streak>=3?2:1);
        if (seeded) { Write(delta,now); return; }
        pending = Math.Max(-1000,Math.Min(1000,pending+delta));
        if (!reading) { reading=true; ReadGain(now); }
    }
    // Returning true keeps replies to bridge requests off the editor port.
    public bool Observe(bool hardware,byte[] frame,long now)
    {
        if (frame.Length<18 || frame[frame.Length-1]!=247) return false;
        for (int i=0; i<header.Length; i++) if (frame[i]!=header[i]) return false;
        int size=frame[14], action=frame[10];
        if (frame[11]!=0 || frame[12]!=0 || frame[13]!=0 || frame[15]!=0 || frame.Length!=18+(size*8+6)/7) return false;

        int checksum=0;
        for (int i=0;i<frame.Length-1;i++) checksum^=frame[i];
        if ((checksum & 127)!=0) return false;
        bool localRead = false;
        if (action == 14)
        {
            ExpireReads(now);
            if (!hardware && size == 0)
            {
                reads.Enqueue((false, now));
                return false;
            }
            if (hardware && size == 4 && reads.Count > 0) localRead = reads.Dequeue().local;
        }
        if (hardware && action==2 && size==40 && acks>0 && now<expires) { acks--; return true; }
        if (!hardware && action==2 && size==4)
        {
            acks=0; // Preserve the editor's own reply when writes overlap.
            float f=BitConverter.ToSingle(BitConverter.GetBytes(Unpack(frame)),0);
            if (!(f>=0 && f<=1)) return false;
            value=(int)Math.Floor(f*1000+0.5);
        }
        else if (hardware && ((action==13 && size==40) || (localRead && ((reading && now-lastTurn<110) || (probeOutstanding && now-lastProbe<1500)))))
            value=Math.Min(1000,(int)(((Unpack(frame)&65535)*1000+32767)/65534));
        else return localRead;
        int delta=(reading && now-lastTurn<110) ? pending : 0;
        probeOutstanding=false;
        seeded=true; reading=false; pending=0;
        if (hardware && action==14 && delta!=0) Write(delta,now);
        else Display();
        return localRead;
    }
    public static void Test()
    {
        var writes = new List<byte[]>();
        var absolute = new Gain(writes.Add, _ => {});
        absolute.DeckInput(12, 0); // Relative seed request is outstanding.
        foreach (int position in new[]{0, 410, 370, 1000, 1, 999, 370}) {
            writes.Clear();
            absolute.SetAbsolute(position, 30);
            var frame = writes.Single();
            if (frame[8] != 11 || frame[10] != 2 || frame[14] != 4 ||
                BitConverter.Int32BitsToSingle((int)Unpack(frame)) != position / 1000f)
                throw new Exception("Absolute Gain payload mismatch");
        }
        absolute.Observe(true, absolute.Frame(14,4,new byte[5]),31);
        if (writes.Count != 1 || absolute.DeckInput(0,32) != 370)
            throw new Exception("Stale seed changed released Gain");
        var probes = new System.Collections.Generic.List<byte[]>();
        var deck = new Gain(probes.Add, _ => {});
        if (deck.DeckInput(0,0).HasValue || probes.Count!=1 || probes[0][10]!=14)
            throw new Exception("Initial deck read");
        var reply=deck.Frame(14,4,new byte[]{127,63,96,0,0});
        if (!deck.Observe(true,reply,10)) throw new Exception("Bridge read leaked to editor");
        if (deck.DeckInput(0,20)!=1000 || probes.Count!=1) throw new Exception("Deck readback");
        var request=deck.Frame(14,0,Array.Empty<byte>());
        deck.Observe(false,request,1499);
        deck.DeckInput(0,1500);
        if (deck.Observe(true,reply,1501) || !deck.Observe(true,reply,1502))
            throw new Exception("Interleaved editor and idle bridge reads");
        deck.DeckInput(1,2000);
        deck.Observe(false,request,2001);
        if (!deck.Observe(true,reply,2002) || deck.Observe(true,reply,2003))
            throw new Exception("Interleaved dial and editor reads");
        var sent=new System.Collections.Generic.List<byte[]>();
        var bassFrames = new List<byte[]>();
        var bass = new Gain(bassFrames.Add, _ => {}, 12);
        bass.DeckInput(1, 500);
        if (bassFrames.Count != 1 || bassFrames[0][8] != 12 || bassFrames[0][10] != 14)
            throw new Exception("Bass read address");
        if (bass.Observe(true, reply, 501) || bassFrames.Count != 1)
            throw new Exception("Gain reply applied to Bass");
        if (!bass.Observe(true, bass.Frame(14,4,new byte[]{0,0,0,0,0}), 502)
            || bassFrames.Count != 2 || bassFrames[1][8] != 12 || bassFrames[1][10] != 2)
            throw new Exception("Bass readback and write");
        var masterFrames = new List<byte[]>();
        var master = new Gain(masterFrames.Add, _ => {}, 145);
        master.DeckInput(-1, 510);
        if (masterFrames.Single()[8] != 17 || masterFrames.Single()[9] != 1)
            throw new Exception("Dual-master 14-bit parameter address");
        if (master.Observe(true, bass.Frame(14,4,new byte[5]),511))
            throw new Exception("Unrelated parameter consumed");
        var leds=new System.Collections.Generic.List<byte[]>();
        var gain=new Gain(sent.Add,leds.Add);
        gain.Turn(new byte[]{176,4,127},0);
        if (BitConverter.ToString(sent.Single())!="F0-00-01-74-15-01-3A-00-0B-00-0E-00-00-00-00-00-2E-F7") throw new Exception("Gain read");
        gain.Observe(true,gain.Frame(14,4,new byte[]{127,63,96,0,0}),5);
        if (sent.Count!=2 || sent[1][10]!=2 || leds.Count!=1) throw new Exception("Gain seed");
        gain.Observe(false,gain.Frame(2,4,new byte[]{0,0,0,3,120}),10); // 0.5f
        if (leds.Last()[2]!=64) throw new Exception("Editor gain feedback");
        gain.Turn(new byte[]{176,4,1},20);
        var ack=gain.Frame(2,40,new byte[46]);
        if (!gain.Observe(true,ack,25) || gain.Observe(true,ack,26)) throw new Exception("Gain ACK guard");
        gain.Observe(true,gain.Frame(13,40,new byte[46]),30);
        if (leds.Last()[2]!=0) throw new Exception("Hardware gain feedback");
    }
}
