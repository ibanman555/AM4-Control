using System;
using System.Linq;

// Each client sees the same hardware replies. Never echo a reply or use it
// to trigger a write. Relative turns cannot overwrite a competing absolute edit.
internal sealed class SharedGain
{
    static readonly byte[] Header = {240,0,1,116,21,1,58,0,11,0};
    readonly Action<byte[]> send;
    readonly Action<string> log;
    int? value;
    bool refreshPending;
    long lastDisplay = -1000, lastRefresh = -1000;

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

    internal int? Input(int address, int ticks, long now = 0)
    {
        if (address != 11) return null;
        if (ticks != 0)
        {
            refreshPending = true;
            var frame = Request(ticks > 0 ? 3 : 5);
            for (int i = 0; i < Math.Abs(ticks); i++) send(frame);
        }
        else if (refreshPending && now - lastDisplay >= 150 && now - lastRefresh >= 300)
        {
            // Captured AM4-Edit display request (0x0D), once per outstanding
            // group of turns. A missing response never schedules another read.
            refreshPending = false;
            lastRefresh = now;
            send(Request(13));
        }
        return value;
    }

    internal void Observe(byte[] f, long now = 0)
    {
        if (f.Length < 18 || !f.AsSpan(0,10).SequenceEqual(Header)) return;
        log("RX " + Convert.ToHexString(f));
        if (f[^1] != 247 || f[^2] != Checksum(f) || f[11] != 0 || f[12] != 0 ||
            f[13] != 0 || f[15] != 0) return;
        bool read = f[10] == 14 && f[14] == 4 && f.Length == 23;
        bool display = (f[10] is 2 or 3 or 5 or 13) && f[14] == 40 && f.Length == 64;
        if (!read && !display) return;
        int raw = (f[16] << 1 | f[17] >> 6) | (((f[17] & 63) << 2 | f[18] >> 5) << 8);
        if (raw > 65534) return;
        value = (raw * 1000 + 32767) / 65534;
        if (f[10] == 13)
        {
            lastDisplay = now;
            refreshPending = false;
        }
        log($"GAIN {value} source={f[10]}");
    }

    internal static void Test()
    {
        var sent = new System.Collections.Generic.List<byte[]>();
        var g = new SharedGain(sent.Add, _ => {});
        if (g.Input(12,1) != null || g.Input(11,0) != null || sent.Count != 0)
            throw new Exception("Unexpected startup traffic");

        // Replayed from rig capture. Includes the zero-filled status frame
        // which occurs repeatedly while actual hardware Gain is nonzero.
        string[] frames = {
            "F000017415013A000B00050000002800421A6353653813571F0D05631140000000000000000000000000000000000000000000000000000000000000000059F7",
            "F000017415013A000B000300000028001C1D0423664563681F0D05632950000000000000000000000000000000000000000000000000000000000000000008F7",
            "F000017415013A000B000200000028002B073D236E56636A1E4C25630954000000000000000000000000000000000000000000000000000000000000000040F7",
            "F000017415013A000B000D00000028006B506D17303E5F071F0C45633154000000000000000000000000000000000000000000000000000000000000000042F7",
            "F000017415013A000B00260000000400000000000002F7"
        };
        int[] expected = {420,454,115,265,265};
        for (int i=0;i<frames.Length;i++)
        {
            g.Observe(Convert.FromHexString(frames[i]));
            if (g.Input(11,0)!=expected[i]) throw new Exception("Recorded feedback " + i);
        }
        for (int i=0;i<1000;i++)
            if (g.Input(11,0)!=265 || sent.Count!=0) throw new Exception("Idle polling regression");
        if (g.Input(11,-1)!=265) throw new Exception("Turn cleared the displayed value");
        if (sent.Count!=1 || sent[0][10]!=5 || g.Input(11,0)!=265) throw new Exception("Relative turn feedback");
        var bad=Convert.FromHexString(frames[3]);
        bad[^2]^=1;
        g.Observe(bad);
        if (g.Input(11,0)!=265) throw new Exception("Invalid reply changed confirmed value");
        g.Observe(Convert.FromHexString(frames[0]));
        if (g.Input(11,0)!=420) throw new Exception("Next confirmation did not refresh display");
        if (g.Input(11,0,400)!=420 || sent.Count!=2 ||
            Convert.ToHexString(sent[1])!="F000017415013A000B000D00000000002DF7")
            throw new Exception("Missing captured editor display request");
        for (int i=1;i<=100;i++) g.Input(11,0,400+i*300);
        if (sent.Count!=2) throw new Exception("Idle retry regression");
        g.Input(11,1,31000);
        g.Observe(Convert.FromHexString(frames[3]),31001);
        g.Input(11,0,32000);
        if (sent.Count!=3) throw new Exception("Redundant display request");
    }
}
