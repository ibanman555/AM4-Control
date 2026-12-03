using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class FullControls
{
    static readonly int[] AmpAddresses = {0,11,12,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145};
    // Seen in Edit's loopback request stream. Its complete replies paused during
    // the Direct freeze, while Gain write acknowledgments continued normally.
    static readonly byte[] PanelRead = Convert.FromHexString("F000017415013A00660F0D00000000004FF7");
    long? lastPanelReply;
    long? lastPanelProbe;
    readonly Action<byte[]> send;
    readonly Action<string> log;
    readonly int channel;
    readonly DirectDial direct;
    readonly Dictionary<int,SharedGain> amps = new();

    internal FullControls(Action<byte[]> send, Action<string> log, int channel)
    {
        this.send=send;
        this.log=log;
        this.channel=channel;
        direct=new DirectDial(send);
        Reset();
    }

    void Reset()
    {
        lastPanelReply=null;
        lastPanelProbe=null;
        foreach (int address in AmpAddresses) amps[address]=new SharedGain(send,log,address);
    }

    internal int? Input(int address,int ticks,long now)
    {
        if (!amps.TryGetValue(address,out var amp)) return null;
        var result=amp.Input(address,ticks,now);
        if (address==11 && ticks!=0 && lastPanelReply.HasValue)
        {
            long age=now-lastPanelReply.Value;
            if (age>=250 && age<4000 && (!lastPanelProbe.HasValue || now-lastPanelProbe.Value>=750))
            {
                lastPanelProbe=now;
                log($"PANEL_READ quiet_ms={age}");
                send(PanelRead);
            }
        }
        return result;
    }

    internal string Command(string line,long now)
    {
        log("CMD " + line);
        if (!line.StartsWith("PRESET ",StringComparison.Ordinal)) return direct.Command(line,now);
        if (!int.TryParse(line.Substring(7),out int pc) || pc<0 || pc>103) return "PRESET ERROR";
        send(new byte[]{(byte)(0xC0+channel-1),(byte)pc});
        Reset();
        return "PRESET SENT";
    }

    internal void Observe(byte[] f,long now)
    {
        if (f.Length==2 && f[0]==0xC0+channel-1) { Reset(); return; }
        if (f.Length<18 || f[0]!=240 || f[1]!=0 || f[2]!=1 || f[3]!=116 || f[4]!=21 || f[5]!=1) return;
        if (f.Length==64 && f[14]==40 && f[15]==0 && f[^1]==247 &&
            f.AsSpan(0,14).SequenceEqual(PanelRead.AsSpan(0,14)))
        {
            int xor=0;
            foreach (byte b in f.AsSpan(0,f.Length-1)) xor^=b;
            if ((xor & 127)==0) lastPanelReply=now;
        }
        if (f[6]==58 && f[7]==0 && amps.TryGetValue(f[8]+128*f[9],out var amp)) amp.Observe(f,now);
        else if (f[10] is 2 or 3 or 5 or 7 or 13) log("RX " + Convert.ToHexString(f));
        direct.Observe(true,f,now);
    }

    internal static void Test()
    {
        var sent=new List<byte[]>();
        var controls=new FullControls(sent.Add,_=>{},16);
        foreach (int address in AmpAddresses)
        {
            controls.Input(address,1,100);
            var f=sent.Last();
            if (f[6]!=58 || f[8]+128*f[9]!=address || f[10]!=3) throw new Exception("AMP address " + address);
        }
        if (controls.Command("DIRECT 146 145 5 2",200)!="DIRECT SENT" || sent.Last()[10]!=5)
            throw new Exception("Effect encoder routing");
        if (controls.Command("PRESET 103",250)!="PRESET SENT" || !sent.Last().SequenceEqual(new byte[]{0xCF,103}))
            throw new Exception("Program Change routing");
        int count=sent.Count;
        if (controls.Command("PRESET 104",300)!="PRESET ERROR" || controls.Input(777,1,300)!=null || sent.Count!=count)
            throw new Exception("Unmapped control or preset emitted MIDI");
        sent.Clear();
        var reply=new byte[64];
        PanelRead.AsSpan(0,14).CopyTo(reply);
        reply[14]=40;
        reply[^2]=(byte)(PanelRead[^2]^40);
        reply[^1]=247;
        controls.Observe(reply,500);
        controls.Input(11,1,633); // Largest ordinary gap in loopback capture.
        controls.Input(11,1,800);
        controls.Input(11,1,990); // A lost reply cannot create a request per tick.
        controls.Input(11,0,1600);
        controls.Input(12,1,1610);
        if(sent.Count(f=>f.SequenceEqual(PanelRead))!=1) throw new Exception("AMP panel read pacing");
        controls.Observe(reply,1630);
        controls.Input(11,1,1640);
        controls.Input(11,1,6000);
        if(sent.Count(f=>f.SequenceEqual(PanelRead))!=1) throw new Exception("Healthy or inactive panel probed");
    }
}
