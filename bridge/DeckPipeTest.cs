using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal static class DeckPipeTest
{
    public static async Task Run()
    {
        string name = "AM4-Control-Test-" + Guid.NewGuid();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int value=500;
        var server=DeckPipe.Serve((address,ticks)=>Interlocked.Add(ref value,ticks),
            cmd=>"DIRECT SENT",stop.Token,name);
        async Task Exchange(string command,string expected)
        {
            using var client = new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
            await client.ConnectAsync(stop.Token);
            using var writer = new StreamWriter(client,Encoding.ASCII,256,true){ AutoFlush=true };
            using var reader = new StreamReader(client,Encoding.ASCII,false,256,true);
            await writer.WriteLineAsync(command);
            if(await reader.ReadLineAsync(stop.Token)!=expected) throw new Exception("Unexpected reply to "+command);
        }
        try {
            using var idle=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
            await idle.ConnectAsync(stop.Token);
            await Exchange("TURN 4","504");
            await Exchange("TURN -2","502");
            await Exchange("GET","502");
        } finally {
            stop.Cancel();
            try { await server; } catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        }
    }
}
