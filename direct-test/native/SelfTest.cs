using System.Text.Json;
internal static class SelfTest
{
    internal static void Run()
    {
        void Check(bool value,string reason){if(!value)throw new Exception(reason);}
        var sent=new List<byte[]>();
        bool Run(string command)=>Wire.Run(command,sent.Add);
        #if !PORTABLE
        Check(Environment.Is64BitProcess && OperatingSystem.IsWindows(),"Windows x64");
#endif
        Check(Run("SET 11 500") && Convert.ToHexString(sent.Single())=="F000017415013A000B0002000000040000000003785DF7","known Gain 5.00");
        foreach(var addr in Wire.Amp)foreach(int target in new[]{0,1,500,999,1000}){
            Check(Run($"SET {addr} {target}") && Wire.Word(sent.Last(),8)==addr && Wire.Frame(sent.Last()),"AMP packing");
        }
        Check(Run("DIRECT 146 145 3 2") && Wire.Frame(sent.Last()) && sent[^2].SequenceEqual(sent.Last()) &&
              Wire.Word(sent.Last(),6)==146 && Wire.Word(sent.Last(),8)==145,"high septets");
        Check(Run("DIRECT 58 46 2 1") && sent.Last().Skip(16).Take(5).SequenceEqual(new byte[]{0,0,16,3,120}),"toggle on");
        Check(Run("DIRECT 58 46 2 0") && sent.Last().Skip(16).Take(5).All(x=>x==0),"toggle off");
        Check(Run("DIRECT 58 3 7 1") && Wire.Frame(sent.Last()),"bypass");
        Check(Run("PRESET 103") && sent.Last().SequenceEqual(new byte[]{192,103}),"preset");
        int n=sent.Count;
        foreach(var cmd in new[]{"PRESET -1","PRESET 104","SET 11 -1","SET 11 1001","SET 123 1","DIRECT 58 3 7 2",
            "DIRECT 58 11 14 1","DIRECT 58 11 13 1","DIRECT 58 11 3 128","DIRECT 999 1 3 1","GET",""})
            Check(!Run(cmd) && sent.Count==n,"rejection "+cmd);
        // Rig frames from experimental/direct-midi SharedGain.Test, including
        // the zero status packet, and an independent formatted sample.
        string[] frames = {
            "F000017415013A000B00050000002800421A6353653813571F0D05631140000000000000000000000000000000000000000000000000000000000000000059F7",
            "F000017415013A000B000300000028001C1D0423664563681F0D05632950000000000000000000000000000000000000000000000000000000000000000008F7",
            "F000017415013A000B000200000028002B073D236E56636A1E4C25630954000000000000000000000000000000000000000000000000000000000000000040F7",
            "F000017415013A000B000D00000028006B506D17303E5F071F0C45633154000000000000000000000000000000000000000000000000000000000000000042F7",
            "F000017415013A000B00260000000400000000000002F7"
        };
        int[] expected = {420,454,115,265,265};
        for(int i=0;i<frames.Length;i++){
            var f=Convert.FromHexString(frames[i]);
            Check(Wire.Frame(f),"header");
            var r=Wire.Decode(f);
            Check(i==4?r==null:r?.value==expected[i],"recorded gain");
            if(i<4)Check(!string.IsNullOrEmpty(r.caption),"formatted text");
            f[^2]^=1;
            Check(!Wire.Frame(f) && Wire.Decode(f)==null,"bad XOR");
            Check(!Wire.Frame(f[..^1]),"truncation");
        }
        foreach(var (block,address,action,expectedMarker) in new[]{
            (2,2022,13,true),(206,2022,13,true),(62,2022,13,true),(1,2022,13,true),
            (206,63,13,true),(58,2022,13,false),(206,2022,2,false),(58,11,13,false)}){
            var f=Convert.FromHexString(frames[3]);
            f[6]=(byte)(block&127);f[7]=(byte)(block>>7);
            f[8]=(byte)(address&127);f[9]=(byte)(address>>7);f[10]=(byte)action;
            f[^2]=0;
            for(int i=0;i<f.Length-2;i++)f[^2]^=(byte)(f[i]&127);
            Check(Wire.Frame(f) && Engine.RefreshMarker(Wire.Decode(f))==expectedMarker,"marker filter");
            f[^2]^=1;
            Check(!Engine.RefreshMarker(Wire.Decode(f)),"corrupt marker");
        }
        Console.WriteLine("PASS passive refresh marker filtering and bad checksum rejection");
        var devices=new[]{("AM4 Control (A)","x"),("AM4 MIDI In","1"),("AM4 Control (B)","y")};
        Check(Engine.Unique(devices,"AM4 MIDI In")=="1" && Engine.Unique(devices,"AM4 MIDI Out")==null &&
              Engine.Unique(devices.Concat(devices),"AM4 MIDI In")==null,"physical only");
        Console.WriteLine("PASS exact endpoint selection, captured replies, zero status, XOR, SET, PC, nudge, toggles, rejection");
        var path=Path.GetTempFileName();
        try{
            using(var trace=new TraceLog(path)){
                for(int i=0;i<50000 && trace.Active;i++){
                    if(i%32==0)Thread.Sleep(2);
                    trace.Log("fill",new string('x',32000));
                }
            }
            Check(new FileInfo(path).Length is <=TraceLog.Limit and >319000000,"320 MB bound");
            using(var trace=new TraceLog(path)){trace.Log("restart");}
            var rows=File.ReadAllLines(path);
            Check(rows.Length==2 && JsonDocument.Parse(rows[0]).RootElement.GetProperty("evt").GetString()=="restart","truncate");
            using(var disabled=new TraceLog(null)){Check(!disabled.Active,"disable");}
        } finally {File.Delete(path);}
        Console.WriteLine("PASS engine log limit, restart and disable");
    }
}
