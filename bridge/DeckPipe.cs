using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Each plugin process has an independent stream. The MIDI route serializes commands.
internal static class DeckPipe
{
    internal static async Task Serve(Func<int, int, int?> adjust, Func<string,string> direct, CancellationToken stop, string name = "AM4-Control-Gain-v1")
    {
        using var group = CancellationTokenSource.CreateLinkedTokenSource(stop);
        async Task Listener()
        {
            try { await ServeClient(name, adjust, direct, group.Token); }
            finally { group.Cancel(); }
        }
        await Task.WhenAll(Listener(), Listener(), Listener(), Listener());
    }
    static async Task ServeClient(string name, Func<int,int,int?> adjust, Func<string,string> direct, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(name,
                PipeDirection.InOut, 4, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.WaitForConnectionAsync(stop);
            try
            {
                using var reader = new StreamReader(pipe, Encoding.ASCII, false, 256, true);
                using var writer = new StreamWriter(pipe, Encoding.ASCII, 256, true) { AutoFlush = true };
                string line;
                while ((line = await reader.ReadLineAsync(stop)) != null)
                {
                    if (line.StartsWith("PRESET ") || line.StartsWith("LEARN ") || line.StartsWith("DIRECT "))
                    {
                        await writer.WriteLineAsync(direct(line));
                        continue;
                    }
                    bool isBass = line.StartsWith("BASS TURN ", StringComparison.Ordinal);
                    if (isBass) line = line.Substring(5);
                    int address = isBass ? 12 : 11;
                    string prefix = isBass ? "BASS " : "";
                    if (line.StartsWith("AMP ", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(' ');
                        if (parts.Length != 4 || parts[2] != "TURN" || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out address))
                        {
                            await writer.WriteLineAsync("ERROR");
                            continue;
                        }
                        line = "TURN " + parts[3];
                        prefix = "AMP ";
                    }
                    int ticks = 0;
                    if (line != "GET" && (!line.StartsWith("TURN ", StringComparison.Ordinal)
                        || !int.TryParse(line.Substring(5), NumberStyles.AllowLeadingSign,
                            CultureInfo.InvariantCulture, out ticks) || ticks < -127 || ticks > 127))
                    {
                        await writer.WriteLineAsync("ERROR");
                        continue;
                    }
                    int? value = adjust(address, ticks);
                    await writer.WriteLineAsync(prefix + (value?.ToString(CultureInfo.InvariantCulture) ?? "WAIT"));
                }
            }
            catch (IOException) { /* Plugin closed or restarted. Accept its next connection. */ }
        }
    }
}
