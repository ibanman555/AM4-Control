using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class FullControls
{
    static readonly int[] AmpAddresses = {0,11,12,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145};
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
        foreach (int address in AmpAddresses) amps[address]=new SharedGain(send,log,address);
    }

    internal int? Input(int address,int ticks,long now) =>
        amps.TryGetValue(address,out var amp) ? amp.Input(address,ticks,now) : null;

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
    }
}
