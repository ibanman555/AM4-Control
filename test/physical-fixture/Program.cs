using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
class Fixture
{
    static async Task Main()
    {
        var gate=new object();
        var clock=Stopwatch.StartNew();
        var controls=new Dictionary<int,Gain>();
        int? Adjust(int address,int ticks)
        {
            lock(gate) {
                if(!controls.TryGetValue(address,out var g)){
                    g=new Gain(frame=>{
                        if(frame[10]==14){
                            // Synthetic half-scale hardware read response.
                            var reply=new byte[23];
                            Array.Copy(frame,reply,16);reply[14]=4;
                            reply[16]=127;reply[17]=95;reply[18]=96;reply[22]=247;
                            for(int j=0;j<21;j++)reply[21]^=reply[j];
                            reply[21]&=127;
                            controls[address].Observe(true,reply,clock.ElapsedMilliseconds);
                        } else Console.WriteLine("WRITE "+Convert.ToHexString(frame));
                    },_=>{},address);
                    controls[address]=g;
                }
                Console.WriteLine("INPUT "+address+" "+ticks);
                return g.DeckInput(ticks,clock.ElapsedMilliseconds);
            }
        }
        using var stop=new CancellationTokenSource();
        var server=DeckPipe.Serve(Adjust,line=>"DIRECT SENT",stop.Token);
        Console.WriteLine("READY");
        await Console.In.ReadLineAsync();
        stop.Cancel();
        try { await server; } catch(OperationCanceledException){}
    }
}
