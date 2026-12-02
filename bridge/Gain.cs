using System;
using System.Linq;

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
    public int? DeckInput(int ticks, long now)
    {
        byte[] cc = {176, 4, ticks > 0 ? (byte)127 : (byte)1};
        for (int i = 0; i < Math.Abs(ticks); i++) Turn(cc, now);
        if (ticks == 0 && now-lastTurn >= 250 && now-lastProbe >= 1500)
        {
            lastProbe = now;
            probeOutstanding = true;
            send(Frame(14,0,Array.Empty<byte>()));
        }
        return displayKnown ? value : (int?)null;
    }
    public Gain(Action<byte[]> send, Action<byte[]> ring) { this.send = send; this.ring = ring; }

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
        if (!reading) { reading=true; send(Frame(14,0,new byte[0])); }
    }
    // True consumes only a matching local write acknowledgement.
    public bool Observe(bool hardware,byte[] frame,long now)
    {
        if (frame.Length<18 || frame[frame.Length-1]!=247) return false;
        for (int i=0; i<header.Length; i++) if (frame[i]!=header[i]) return false;
        int size=frame[14], action=frame[10];
        if (frame[11]!=0 || frame[12]!=0 || frame[13]!=0 || frame[15]!=0 || frame.Length!=18+(size*8+6)/7) return false;
        if (size!=4 && size!=40) return false;
        int checksum=0;
        for (int i=0;i<frame.Length-1;i++) checksum^=frame[i];
        if ((checksum & 127)!=0) return false;
        if (hardware && action==2 && size==40 && acks>0 && now<expires) { acks--; return true; }
        if (!hardware && action==2 && size==4)
        {
            acks=0; // Preserve the editor's own reply when writes overlap.
            float f=BitConverter.ToSingle(BitConverter.GetBytes(Unpack(frame)),0);
            if (!(f>=0 && f<=1)) return false;
            value=(int)Math.Floor(f*1000+0.5);
        }
        else if (hardware && ((action==13 && size==40) || (action==14 && size==4 && ((reading && now-lastTurn<110) || (probeOutstanding && now-lastProbe<1500)))))
            value=Math.Min(1000,(int)(((Unpack(frame)&65535)*1000+32767)/65534));
        else return false;
        int delta=(reading && now-lastTurn<110) ? pending : 0;
        probeOutstanding=false;
        seeded=true; reading=false; pending=0;
        if (hardware && action==14 && delta!=0) Write(delta,now);
        else Display();
        return false;
    }
    public static void Test()
    {
        var probes = new System.Collections.Generic.List<byte[]>();
        var deck = new Gain(probes.Add, _ => {});
        if (deck.DeckInput(0,0).HasValue || probes.Count!=1 || probes[0][10]!=14)
            throw new Exception("Initial deck read");
        deck.Observe(true,deck.Frame(14,4,new byte[]{127,63,96,0,0}),10);
        if (deck.DeckInput(0,20)!=1000 || probes.Count!=1) throw new Exception("Deck readback");
        var sent=new System.Collections.Generic.List<byte[]>();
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
