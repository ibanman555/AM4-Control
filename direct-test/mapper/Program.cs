// Historical 0.2.0 launcher, kept for the Direct Test regression suite only.
// The desktop project compiles Session.cs directly and excludes this file.
using System.Diagnostics;
using System.Text;
using System.Text.Json;

sealed partial class Mapper
{
    int Run(bool smoke){
        var si=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Dir};
        foreach(string a in new[]{"-STA","-NoLogo","-NoProfile","-NonInteractive","-ExecutionPolicy","RemoteSigned","-File",Path.Combine(Dir,"Mapper.ps1"),"-ParentId",Environment.ProcessId.ToString()})si.ArgumentList.Add(a);
        if(smoke)si.ArgumentList.Add("-Smoke");
        using var ui=Process.Start(si);var errors=ui.StandardError.ReadToEndAsync();
        try{
            while(ui.StandardOutput.ReadLine() is string line){
                object result;
                try{using var doc=JsonDocument.Parse(line);result=Handle(doc.RootElement);}
                catch(Exception e){log?.Log("error",e.Message);result=new{ok=false,error=e.Message};}
                ui.StandardInput.WriteLine(JsonSerializer.Serialize(result));ui.StandardInput.Flush();
            }
            ui.WaitForExit();
            if(ui.ExitCode!=0)throw new Exception("Mapper UI could not run. "+errors.GetAwaiter().GetResult());
            return 0;
        } finally {if(!ui.HasExited)ui.StandardInput.Close();}
    }
    static int Main(string[] args){
        try{
            if(args.SequenceEqual(new[]{"--self-test"})){using var check=new Mapper();return check.table.Count>10000?0:2;}
            using var guard=new Mutex(false,@"Local\AM4.Direct.Test.054",out var unique);
            Require(unique,"Press Back in Direct Test or close the other mapper first.");
            using var bridge=new Mutex(false,@"Local\AM4-Control-Managed-Bridge");
            try{Require(bridge.WaitOne(0),"Stop the standalone Bridge first.");}catch(AbandonedMutexException){}
            try{using var mapper=new Mapper();return mapper.Run(args.SequenceEqual(new[]{"--ui-smoke"}));}finally{bridge.ReleaseMutex();}
        }catch(Exception e){if(args.Length==0)MessageBox(IntPtr.Zero,e.Message,"AM4 Parameter Mapper",16);
            else Console.Error.WriteLine(e);
            return 1;}
    }
}
