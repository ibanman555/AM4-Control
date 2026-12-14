using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;

internal sealed class TraceLog : IDisposable
{
    public const long Limit=320000000;
    private readonly Channel<Entry> queue=Channel.CreateBounded<Entry>(4096);
    private readonly Task drain;
    private volatile bool active;
    private long dropped;
    private record Entry(DateTime utc,long qpc,string evt,object data);
    public TraceLog(string file,long limit=Limit)
    {
        if(file==null)return;
        try {
            var stream=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.Read,65536);
            active=true;
            drain=Task.Run(async ()=>{
                try {
                    using(stream){
                        long used=0,flushed=0;
                        await foreach(var row in queue.Reader.ReadAllAsync()){
                            byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(row);
                            if(used+bytes.Length+1>limit)break;
                            stream.Write(bytes);stream.WriteByte(10);used+=bytes.Length+1;
                            if(used-flushed>=32768 || row.evt=="start"){stream.Flush();flushed=used;}
                        }
                    }
                } catch(Exception) { /* A disk error must not take the MIDI route down. */ }
                finally {active=false;}
            });
        } catch(IOException){} catch(UnauthorizedAccessException){}
    }
    public bool Active=>active;
    public void Log(string evt,object data=null)
    {
        if(!active)return;
        if(!queue.Writer.TryWrite(new(DateTime.UtcNow,Stopwatch.GetTimestamp(),evt,data)))Interlocked.Increment(ref dropped);
    }
    public void Dispose()
    {
        Log("stop",new{dropped=Interlocked.Read(ref dropped)});
        queue.Writer.TryComplete();
        drain?.Wait(1000);
    }
}
