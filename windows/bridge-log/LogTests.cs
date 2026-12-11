using System;
using System.IO;
using System.Threading;

internal static partial class Program
{
    static void TestLog(bool fullSize)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "contents of previous session");
            using (var file = new SessionFile(path, 7))
            {
                using var liveReader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (liveReader.Length != 0 || !file.Write("é", new byte[]{255}) ||
                    file.Write("x") || liveReader.Length != 7)
                    throw new Exception("Session truncation or UTF-8 record boundary failed");
            }
            using (var file = new SessionFile(path, 5))
                if (file.Write("abcd") || file.Write("") || new FileInfo(path).Length != 0)
                    throw new Exception("Oversize record was partially written or logging resumed");
            using (var capture = new Capture(path))
            {
                capture.Packet(false, new byte[]{0xf0,0xf7});
                capture.Packet(true, new byte[]{0xf0,1});
                if (capture.Summary() != "EDIT>HW 1 (1 complete SysEx), HW>EDIT 1 (0 complete SysEx), missing log entries 0")
                    throw new Exception("Counter regression");
            }
            var lines = File.ReadAllLines(path);
            if (lines.Length != 2 || !lines[0].EndsWith(" EDIT>HW F0 F7") || !lines[1].EndsWith(" HW>EDIT F0 01"))
                throw new Exception("Missing or stale traffic");
            using (var capture = new Capture(path, 1))
            {
                capture.Event("intentionally too large");
                if (!SpinWait.SpinUntil(() => !capture.Logging, 5000)) throw new Exception("Capture did not stop");
                int sends = 0;
                var dial = new DirectDial(f => { sends++; capture.Event("VP>HW", f); });
                if (dial.Command("DIRECT 58 46 3 2",0) != "DIRECT SENT" || sends != 2) throw new Exception("Dial failed");
                capture.Packet(false, new byte[]{0xf0,0xf7});
                if (!capture.Summary().StartsWith("EDIT>HW 1 ")) throw new Exception("Capture cap interrupted counters");
            }
            using var liveReader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (liveReader.Length != 0) throw new Exception("Capture cap failed");
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var capture = new Capture(path))
                capture.Packet(true, new byte[]{0xf0,0xf7});

            if (fullSize)
            {
                using var file = new SessionFile(path, SessionFile.Limit);
                var line = new string('x', 999_998);
                for (int n=0; n<500; n++)
                    if (!file.Write(line)) throw new Exception("Stopped below the 500 MB boundary");
                if (file.Write("") || new FileInfo(path).Length != 500_000_000)
                    throw new Exception("Incorrect production cap");
            }
        }
        finally { File.Delete(path); }
    }
}
