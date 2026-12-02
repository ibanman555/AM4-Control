using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// One plugin process serves every visible instance of the Gain action.
internal static class DeckPipe
{
    internal static async Task Serve(Func<bool, int, int?> adjust, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream("AM4-Control-Gain-v1",
                PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.WaitForConnectionAsync(stop);
            try
            {
                using var reader = new StreamReader(pipe, Encoding.ASCII, false, 256, true);
                using var writer = new StreamWriter(pipe, Encoding.ASCII, 256, true) { AutoFlush = true };
                string line;
                while ((line = await reader.ReadLineAsync(stop)) != null)
                {
                    bool isBass = line.StartsWith("BASS TURN ", StringComparison.Ordinal);
                    if (isBass) line = line.Substring(5);
                    int ticks = 0;
                    if (line != "GET" && (!line.StartsWith("TURN ", StringComparison.Ordinal)
                        || !int.TryParse(line.Substring(5), NumberStyles.AllowLeadingSign,
                            CultureInfo.InvariantCulture, out ticks) || ticks < -127 || ticks > 127))
                    {
                        await writer.WriteLineAsync("ERROR");
                        continue;
                    }
                    int? value = adjust(isBass, ticks);
                    await writer.WriteLineAsync((isBass ? "BASS " : "") + (value?.ToString(CultureInfo.InvariantCulture) ?? "WAIT"));
                }
            }
            catch (IOException) { /* Plugin closed or restarted. Accept its next connection. */ }
        }
    }
}
