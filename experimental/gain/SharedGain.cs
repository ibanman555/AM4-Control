using System;
using System.Linq;

// Each client sees the same hardware replies. Never echo a reply or use it
// to trigger a write. Relative turns cannot overwrite a competing absolute edit.
internal sealed class SharedGain
{
    static readonly byte[] Header = {240,0,1,116,21,1,58,0,11,0};
    readonly Action<byte[]> send;
    readonly Action<string> log;
    long observed = -10000, probe = -10000;
    int? value;

    internal SharedGain(Action<byte[]> send, Action<string> log)
    {
        this.send = send;
        this.log = log;
    }

    static byte Checksum(byte[] frame)
    {
        int xor = 0;
        for (int i = 0; i < frame.Length - 2; i++) xor ^= frame[i];
        return (byte)(xor & 127);
    }

    static byte[] Request(int action)
    {
        var f = new byte[18];
        Header.CopyTo(f, 0);
        f[10] = (byte)action;
        f[^1] = 247;
        f[^2] = Checksum(f);
        return f;
    }

    internal int? Input(int address, int ticks, long now)
    {
        if (address != 11) return null;
        if (ticks != 0)
        {
            var frame = Request(ticks > 0 ? 3 : 5);
            for (int i = 0; i < Math.Abs(ticks); i++) send(frame);
            value = null;
            observed = -10000;
        }
        // Limit probes across both turns and the plugin's 300 ms GET timer.
        if (now - observed >= 1500 && now - probe >= 1500)
        {
            probe = now;
            send(Request(14));
        }
        return now - observed < 3000 ? value : null;
    }

    internal void Observe(byte[] f, long now)
    {
        if (f.Length < 18 || !f.AsSpan(0,10).SequenceEqual(Header)) return;
        log("RX " + Convert.ToHexString(f));
        if (f[^1] != 247 || f[^2] != Checksum(f) || f[11] != 0 || f[12] != 0 ||
            f[13] != 0 || f[15] != 0) return;
        bool read = f[10] == 14 && f[14] == 4 && f.Length == 23;
        bool display = f[10] == 13 && f[14] == 40 && f.Length == 64;
        if (!read && !display) return;
        int raw = (f[16] << 1 | f[17] >> 6) | (((f[17] & 63) << 2 | f[18] >> 5) << 8);
        if (raw > 65534) return;
        value = (raw * 1000 + 32767) / 65534;
        observed = now;
        log($"GAIN {value} source={f[10]}");
    }

    internal static void Test()
    {
        var sent = new System.Collections.Generic.List<byte[]>();
        var g = new SharedGain(sent.Add, _ => {});
        if (g.Input(12,1,0) != null || sent.Count != 0) throw new Exception("Non-Gain traffic");
        g.Input(11,0,0);
        g.Input(11,0,500);
        if (sent.Count != 1 || Convert.ToHexString(sent[0]) != "F000017415013A000B000E00000000002EF7") throw new Exception("Read pacing");
        byte[] reply = new byte[23];
        Request(14).CopyTo(reply,0);
        reply[14]=4; reply[16]=127; reply[17]=63; reply[18]=96; reply[^1]=247;
        reply[^2]=Checksum(reply);
        g.Observe(reply,1000);
        if (g.Input(11,0,1010)!=1000 || sent.Count!=1) throw new Exception("Read feedback");
        g.Input(11,-1,1050);
        if (sent.Count!=2 || sent[1][10]!=5 || g.Input(11,0,1100)!=null) throw new Exception("Relative turn feedback");
        reply[^2]^=1;
        g.Observe(reply,1200);
        if (g.Input(11,0,1200)!=null) throw new Exception("Invalid reply accepted");
        reply[^2]^=1;
        g.Observe(reply,1250);
        if (g.Input(11,0,4300)!=null) throw new Exception("Stale feedback");
    }
}
