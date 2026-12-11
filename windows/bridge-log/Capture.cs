using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Program
{
    sealed class SessionFile : IDisposable
    {
        public const long Limit = 500_000_000;
        static readonly Encoding Utf8 = new UTF8Encoding(false);
        readonly StreamWriter output;
        long remaining;

        public SessionFile(string path, long budget)
        {
            output = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read), Utf8)
            {
                AutoFlush = true,
                NewLine = "\r\n"
            };
            remaining = budget;
        }

        // Reject the whole record if its UTF-8 bytes and CRLF would cross the cap.
        public bool Write(string header, byte[] packet = null)
        {
            long size = Utf8.GetByteCount(header) + 2L;
            if (packet != null && packet.Length > 0) size += 3L * packet.Length;
            if (size > remaining) { remaining = 0; return false; }
            output.Write(header);
            if (packet != null && packet.Length > 0)
            {
                output.Write(' ');
                output.Write(BitConverter.ToString(packet).Replace('-', ' '));
            }
            output.WriteLine();
            remaining -= size;
            return true;
        }

        public void Dispose() => output.Dispose();
    }

    sealed class Capture : IDisposable
    {
        readonly record struct Entry(DateTime Time, string Label, byte[] Packet);
        readonly BlockingCollection<Entry> queue = new(4096);
        readonly Task writer = Task.CompletedTask;
        volatile bool enabled;
        long hw, ed, hwSysEx, edSysEx, lost;

        public bool Logging => enabled;

        public Capture(string path, long budget = SessionFile.Limit)
        {
            try
            {
                var file = new SessionFile(path, budget);
                enabled = true;
                writer = Task.Run(() => WriteQueue(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("Bridge log unavailable: " + ex.Message);
            }
        }

        void WriteQueue(SessionFile file)
        {
            try
            {
                using (file)
                    foreach (var e in queue.GetConsumingEnumerable())
                        if (!file.Write($"{e.Time:O} {e.Label}", e.Packet)) break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("Bridge logging stopped: " + ex.Message);
            }
            finally
            {
                enabled = false;
                while (queue.TryTake(out _)) { }
            }
        }

        public void Event(string message, byte[] packet = null)
        {
            if (enabled && !queue.TryAdd(new Entry(DateTime.UtcNow, message, packet)))
                Interlocked.Increment(ref lost);
        }

        public void Packet(bool hardware, byte[] data)
        {
            bool sysex = CompleteSysEx(data);
            if (hardware) { Interlocked.Increment(ref hw); if (sysex) Interlocked.Increment(ref hwSysEx); }
            else { Interlocked.Increment(ref ed); if (sysex) Interlocked.Increment(ref edSysEx); }
            Event(hardware ? "HW>EDIT" : "EDIT>HW", data);
        }

        public string Summary() =>
            $"EDIT>HW {Interlocked.Read(ref ed)} ({Interlocked.Read(ref edSysEx)} complete SysEx), " +
            $"HW>EDIT {Interlocked.Read(ref hw)} ({Interlocked.Read(ref hwSysEx)} complete SysEx), " +
            $"missing log entries {Interlocked.Read(ref lost)}";

        public void Dispose()
        {
            queue.CompleteAdding();
            writer.GetAwaiter().GetResult();
            queue.Dispose();
        }
    }
}
