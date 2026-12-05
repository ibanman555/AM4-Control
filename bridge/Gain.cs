using System;
using System.Linq;
using System.Collections.Generic;

// State belongs to one connected route. Time is in monotonic milliseconds.
internal sealed class Gain
{
    readonly Action<byte[]> send, ring;
    readonly byte[] header = {240,0,1,116,21,1,58,0,11,0};
    int pendingMin, pendingMax=1000;
    int value, pending, direction, streak, lastRing = -1, acks;
    long lastTurn = -1000, expires;
    bool seeded;
    long nextRead, seedRead, probeRead, seedStarted;
    long lastProbe = -5000;
    bool displayKnown;
    // Gain read responses carry no transaction ID. Track both request sources
    // in wire order under the route lock so Edit receives its own responses.
    readonly Queue<(long id, long time)> reads = new();
    long writeRevision;
    readonly Queue<(long revision, long time)> formattedReads = new();
    void ExpireReads(long now)
    {
        while (reads.Count > 0 && now - reads.Peek().time >= 1500) reads.Dequeue();
    }
    void ReadGain(long now, long id)
    {
        ExpireReads(now);
        reads.Enqueue((id, now));
        send(Frame(14,0,Array.Empty<byte>()));
    }
    public int? DeckInput(int ticks, long now)
    {
        if (ticks != 0) ApplyTicks(ticks, now);
        if (ticks == 0 && now-lastTurn >= 250 && now-lastProbe >= 1500)
        {
            lastProbe = now;
            probeRead = ++nextRead;
            ReadGain(now, probeRead);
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
        writeRevision++;
        send(Frame(2,4,packed));
        Display();
    }
    public void Turn(byte[] cc,long now)
    {
        if (cc.Length!=3 || cc[0]!=176 || cc[1]!=4 || (cc[2]!=127 && cc[2]!=1)) return;
        ApplyTicks(cc[2]==127 ? 1 : -1, now);
    }
    void ApplyTicks(int ticks,long now)
    {
        int sign = Math.Sign(ticks);
        probeRead = 0;
        if (now-lastTurn >= 110) { seeded=false; streak=0; }
        if (seedRead != 0 && now-seedStarted >= 250) seedRead=0;
        if (direction!=sign) streak=0;
        direction=sign; lastTurn=now;
        int delta=0;
        for (int i=0;i<Math.Abs(ticks);i++) {
            streak=Math.Min(20,streak+1);
            delta += sign*(streak>=12?20:streak>=8?10:streak>=5?5:streak>=3?2:1);
        }
        if (seeded) { Write(delta,now); return; }
        // Compose bounded relative movements before the seed arrives. A clockwise
        // turn at maximum followed by one counter-clockwise click must leave maximum.
        if (seedRead==0) { pending=0; pendingMin=0; pendingMax=1000; }
        pendingMin=Math.Clamp(pendingMin+delta,0,1000);
        pendingMax=Math.Clamp(pendingMax+delta,0,1000);
        pending=pendingMin==pendingMax ? 0 : pending+delta;
        if (seedRead == 0)
        {
            seedStarted = now;
            seedRead = ++nextRead;
            ReadGain(now, seedRead);
        }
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
        long readId = 0;
        if (action == 14)
        {
            ExpireReads(now);
            if (!hardware && size == 0)
            {
                reads.Enqueue((0, now));
                return false;
            }
            if (hardware && size == 4 && reads.Count > 0) readId = reads.Dequeue().id;
        }
        if (action==13)
        {
            while (formattedReads.Count>0 && now-formattedReads.Peek().time>=1500)
                formattedReads.Dequeue();
            if (!hardware && size==0) formattedReads.Enqueue((writeRevision,now));
            // Deliver Edit's own reply even if its request predates the latest write.
            // Its old snapshot must not become the starting value for the next detent.
            if (hardware && size==40 && formattedReads.Count>0 &&
                formattedReads.Dequeue().revision!=writeRevision) return false;
        }
        if (hardware && action==2 && size==40 && acks>0 && now<expires) { acks--; return true; }
        if (!hardware && action==2 && size==4)
        {
            acks=0; // Preserve the editor's own reply when writes overlap.
            float f=BitConverter.ToSingle(BitConverter.GetBytes(Unpack(frame)),0);
            if (!(f>=0 && f<=1)) return false;
            value=(int)Math.Floor(f*1000+0.5);
            writeRevision++;
            seedRead=probeRead=0;
            pending=0;
            seeded=true;
            Display();
            return false;
        }
        if (hardware && action==13 && size==40)
        {
            value=Math.Min(1000,(int)(((Unpack(frame)&65535)*1000+32767)/65534));
            // An Edit poll supplies feedback, but cannot complete a private dial read.
            seeded=seedRead==0;
            Display();
            return false;
        }
        if (readId==0) return false;
        if (readId==seedRead)
        {
            seedRead=0;
            if (now-seedStarted>=250) return true;
            value=Math.Min(1000,(int)(((Unpack(frame)&65535)*1000+32767)/65534));
            seeded=true;
            int target=Math.Clamp(value+pending,pendingMin,pendingMax);
            if (target!=value || pending!=0 || pendingMin==pendingMax) Write(target-value,now);
            else Display();
        }
        else if (readId==probeRead)
        {
            probeRead=0;
            value=Math.Min(1000,(int)(((Unpack(frame)&65535)*1000+32767)/65534));
            Display();
        }
        return true;
    }
    public static void Test()
    {
        // AM4 Gain packets from the Dec 3 loopback capture, replayed in adversarial order.
        var formatted=Convert.FromHexString("F000017415013A000B000D0000002800181A0D17350543501F0D0563015C000000000000000000000000000000000000000000000000000000000000000017F7");
        var numeric=Convert.FromHexString("F000017415013A000B000E000000040020300000003AF7");
        var wire=new List<byte[]>();
        var overlap=new Gain(wire.Add,_=>{});
        overlap.DeckInput(0,0); // background probe
        overlap.DeckInput(1,10);
        if (overlap.Observe(true,formatted,11) || !overlap.Observe(true,numeric,12) || wire.Count!=2)
            throw new Exception("Only the private turn seed may trigger a write");
        if (!overlap.Observe(true,numeric,130) || wire.Count!=3 || wire[2][10]!=2)
            throw new Exception("Editor feedback or a prior probe swallowed the first dial tick");
        int raw=(int)(Unpack(numeric)&65535);
        float expected=((raw*1000+32767)/65534+1)/1000f;
        if (BitConverter.Int32BitsToSingle((int)Unpack(wire[2]))!=expected)
            throw new Exception("First detent did not use hardware value plus one step");
        overlap.DeckInput(-1,400);
        overlap.Observe(false,wire[2],410); // later editor change wins
        overlap.Observe(true,numeric,420);
        if(wire.Count!=4) throw new Exception("Cancelled turn replayed over an editor adjustment");
        overlap.DeckInput(1,800);
        overlap.Observe(true,numeric,1100);
        if(wire.Count!=5) throw new Exception("Expired turn replayed after a stalled read");

        var burstFrames=new List<byte[]>();
        var burst=new Gain(burstFrames.Add,_=>{});
        burst.DeckInput(1,0);
        burst.Observe(true,numeric,1);
        var poll=burst.Frame(13,0,Array.Empty<byte>());
        burst.Observe(false,poll,2);
        int? before=burst.DeckInput(1,3);
        if (burst.Observe(true,formatted,4) || burst.DeckInput(1,5)!=before+2)
            throw new Exception("A stale editor poll moved a clockwise burst backwards");
        burst.Observe(false,poll,6);
        burst.Observe(true,formatted,7);
        if(burst.DeckInput(0,8)!=407) throw new Exception("Fresh hardware change was discarded");
        foreach (var (first,second,seedValue,expectedValue) in new[]{
            (8,-1,new byte[]{127,63,96,0,0},999),
            (-8,1,new byte[5],1)})
        {
            var edges=new Gain(_=>{},_=>{});
            edges.DeckInput(first,100);
            edges.DeckInput(second,101);
            edges.Observe(true,edges.Frame(14,4,seedValue),102);
            if (edges.DeckInput(0,103)!=expectedValue)
                throw new Exception("Reversal at the endpoint lost while waiting for the seed");
        }
        foreach (int ticks in new[]{1,-1,8,-13,127,-127}) {
            var batchOut=new List<byte[]>();
            var batch=new Gain(batchOut.Add,_=>{});
            var separate=new Gain(_=>{},_=>{});
            var seed=batch.Frame(2,4,new byte[]{0,0,0,3,120});
            foreach(var g in new[]{batch,separate}) { g.DeckInput(1,0); g.Observe(false,seed,1); }
            batchOut.Clear();
            int? grouped=batch.DeckInput(ticks,2), individual=null;
            for(int i=0;i<Math.Abs(ticks);i++) individual=separate.DeckInput(Math.Sign(ticks),2);
            if(grouped!=individual || batchOut.Count!=1 || batchOut[0][10]!=2)
                throw new Exception("Relative tick grouping failed for "+ticks);
        }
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
