using System.Diagnostics;
using System.Text.Json;
using static Guard;

partial class Mapper
{
    internal JsonElement Call(object request)
    {
        // Both ends live in the same process. Only compiled scan operations reach Handle.
        try {
            var q=JsonSerializer.SerializeToElement(request);
            return JsonSerializer.SerializeToElement(Handle(q));
        }
        catch(Exception ex){log?.Log("error",ex.Message);throw;}
    }
    [STAThread]
    static int Main(string[] args)
    {
        bool test=args.SequenceEqual(new[]{"--self-test"}), smoke=args.SequenceEqual(new[]{"--ui-smoke"});
        if(args.Length!=0 && !test && !smoke)return 2;
        try {
            ApplicationConfiguration.Initialize();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException,true);
            using var guard=new Mutex(false,@"Local\AM4.Direct.Test.054",out var unique);
            Check(unique,"Press Back in Direct Test or close the other mapper first.");
            using var bridge=new Mutex(false,@"Local\AM4-Control-Managed-Bridge");
            try {Check(bridge.WaitOne(0),"Stop the standalone Bridge first.");}
            catch(AbandonedMutexException){ }
            try {
                using var mapper=new Mapper();
                Check(mapper.table.Count==13572,"Unexpected recipe count.");
                if(test){
                    Task.Run(()=>Checks.Run(mapper)).GetAwaiter().GetResult();
                    return 0;
                }
                using var form=new Dashboard(mapper.Call,Path.Combine(Local,"Desktop-0210"));
                if(smoke)form.Shown+=(_,_)=>form.BeginInvoke((Action)form.Smoke);
                Application.Run(form);
                Check(!smoke || (form.SmokePassed && mapper.input==null && mapper.output==null),"Startup smoke failed.");
                return 0;
            } finally {bridge.ReleaseMutex();}
        } catch(Exception ex){
            if(args.Length==0)MessageBox(IntPtr.Zero,ex.Message,"AM4 Parameter Mapper",16);
            else Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}

sealed class Dashboard : Form
{
    readonly Func<object,JsonElement> call;
    readonly string reports;
    readonly TextBox firmware=new(){MaxLength=60,PlaceholderText="e.g. 3.00 beta"};
    readonly CheckBox muted=new(){Text="Muted, disposable preset (0 or 1 block). Full and Validate may delete and replace its block."};
    readonly CheckBox capture=new(){Checked=true,Text="Capture MIDI locally (500 MB maximum)"};
    readonly ProgressBar families=new(),models=new();
    readonly Label blockLabel=new(),modelLabel=new();
    readonly Label current=new(){Text="Idle. Keep AM4-Edit visible beside this window.",AutoEllipsis=true};
    readonly Label counts=new(){Text="Verified  0       Failed  0       Unresolved  0"};
    readonly TextBox activity=new(){ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White};
    readonly Dictionary<string,Button> buttons=new();
    Scan active,last;
    bool exporting,switchReports;
    public bool SmokePassed {get;private set;}
    public Dashboard(Func<object,JsonElement> rpc,string directory)
    {
        call=rpc;reports=directory;
        Text="AM4 Parameter Mapper    •    0.2.10    •    Development";
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10);
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new(788,623);
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        AutoScroll=true;
        void Place(Control c,int x,int y,int w,int h) {c.SetBounds(x,y,w,h); Controls.Add(c);}
        void LabelAt(string text,int y)=>Place(new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft},22,y,145,28);
        Place(new Label{Text="AM4    /    Parameter Mapper",Font=new Font("Segoe UI",15,FontStyle.Bold),
              ForeColor=Color.FromArgb(10,91,86)},20,13,400,36);
        Place(muted,23,53,745,29);
        LabelAt("AM4 firmware",88);
        Place(firmware,170,89,190,29);
        Place(capture,392,88,374,29);
        string[] actions=["Full","Block","Type","Validate","Retry","Stop","Pause","Resume","Export","Reports"];
        string[] captions=["Start Full Automatic Scan","Scan Selected Block","Scan Selected Type",
            "Validate Existing Mappings","Retry Failed Parameters","Stop and Restore",
            "Pause","Resume","Export Verified Mappings","Open Reports"];
        for(int i=0;i<actions.Length;i++){
            string code=actions[i];
            var b=new Button{Text=captions[i],UseVisualStyleBackColor=true};
            buttons.Add(code,b);
            Place(b,22+i%3*251,130+i/3*43,241,37);
            b.Click+=(_,_)=>Command(code);
        }
        var check=new Button{Text="Check TYPE and switches",UseVisualStyleBackColor=true};
        buttons.Add("Check",check);Place(check,273,259,241,37);
        check.Click+=(_,_)=>Command("Check");
        var switches=new Button{Text="Test AMP switches",UseVisualStyleBackColor=true};
        buttons.Add("Switches",switches);Place(switches,524,259,241,37);
        switches.Click+=(_,_)=>Command("Switches");
        Place(new Label{Text="Reload without saving.",TextAlign=ContentAlignment.MiddleRight,
              ForeColor=Color.FromArgb(135,63,20)},524,15,241,32);
        blockLabel.Text="Overall progress";modelLabel.Text="Current block";
        blockLabel.TextAlign=modelLabel.TextAlign=ContentAlignment.MiddleLeft;
        Place(blockLabel,22,310,145,28);Place(families,170,314,594,19);
        Place(modelLabel,22,341,145,28);Place(models,170,345,594,19);
        Place(current,22,380,745,25);Place(counts,22,409,745,25);
        Place(activity,22,440,744,160);
        firmware.TextChanged+=(_,_)=>RefreshButtons();
        muted.CheckedChanged+=(_,_)=>RefreshButtons();
        FormClosing+=(_,e)=>{
            if(active==null && !exporting)return;
            e.Cancel=true;
            if(active!=null){active.Stop=true;Note("Stopping after restoration. Close again when idle.");}
        };
        RefreshButtons();
    }
    void RefreshButtons()
    {
        bool idle=active==null && !exporting, ready=idle && muted.Checked && firmware.Text.Trim()!="";
        muted.Enabled=firmware.Enabled=capture.Enabled=idle;
        foreach(var (key,b) in buttons)b.Enabled=key switch{
            "Reports"=>true,"Export"=>idle && last!=null,"Stop"=>active!=null && !active.Stop,
            "Pause"=>active!=null && !active.Pause && !active.Stop,
            "Resume"=>ready || (active!=null && active.Pause && !active.Stop),_=>ready};
    }
    // Only minimize if our own window obstructs an exact live Edit hit.
    void Uncover()
    {
        if(InvokeRequired){Invoke((Action)Uncover);return;}
        if(active!=null && WindowState!=FormWindowState.Minimized){
            Note("Minimizing to uncover Edit. Restore this window for Pause or Stop.");
            WindowState=FormWindowState.Minimized;
        }
    }
    void Note(string text)
    {
        if(activity.TextLength>24000)activity.Clear();
        activity.AppendText(text+Environment.NewLine);
    }
    void Display(Update u)
    {
        if(u.Message!=null)Note(u.Message);
        if(u.Current!=null)current.Text=u.Current;
        if(u.Counts!=null)counts.Text=u.Counts;
        if(u.Blocks.HasValue)families.Value=u.Blocks.Value;
        if(u.BlockLabel!=null)blockLabel.Text=u.BlockLabel;
        if(u.ModelLabel!=null)modelLabel.Text=u.ModelLabel;
        if(u.Models is int n){
            models.Style=n<0 && active!=null?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
            models.Value=Math.Max(0,n);
        }
    }
    async void Command(string mode)
    {
        if(!buttons[mode].Enabled)return;
        try {
            if(mode=="Reports"){
                if(active!=null){
                    active.ReportRequested=true;
                    Note("Refreshing reports after the current step. Wait for the update before copying files.");
                }
                var selected=switchReports?Path.Combine(reports,"Switches"):reports;
                Directory.CreateDirectory(selected);
                var pi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
                pi.ArgumentList.Add(selected);
                using var viewer=Process.Start(pi);return;
            }
            if(mode=="Export") {
                exporting=true;RefreshButtons();
                try{await Task.Run(last.Export);Note("Reports exported for review.");}
                finally{exporting=false;}
                return;
            }
            if(active!=null){
                if(mode=="Stop"){active.Stop=true;Note("Restoring the current probe before stopping.");}
                if(mode=="Pause"){active.Pause=true;Note("Pause requested at the next restoration boundary.");}
                if(mode=="Resume"){active.Pause=false;Note("Resuming.");}
                return;
            }
            Check(muted.Checked && firmware.Text.Trim()!="","Confirm the safety conditions.");
            var progress=new Progress<Update>(Display);
            switchReports=mode=="Switches";
            if(mode=="Check"){
                exporting=true;
                RefreshButtons();
                var lines=new List<string>{"AM4 Parameter Mapper 0.2.10",DateTime.UtcNow.ToString("O")};
                string output=Path.Combine(reports,"picker-check.txt");
                try {
                    Directory.CreateDirectory(reports);
                    current.Text="Checking TYPE and switch hit regions without MIDI…";
                    var previous=WindowState;
                    try {
                        WindowState=FormWindowState.Minimized;
                        await Task.Run(()=>{
                            Thread.Sleep(350);
                            var ui=new Editor(_=>throw new InvalidOperationException("MIDI disabled in check mode."),lines.Add);
                            ui.CheckPicker();
                        });
                    } finally {WindowState=previous;}
                } catch(Exception ex){lines.Add("Stopped. "+ex.Message);}
                finally {exporting=false;}
                current.Text=lines.Last();
                Note(lines.Last());File.WriteAllLines(output,lines);
                Note("Open Reports for picker-check.txt. No MIDI scan ran.");
                return;
            }
            var run=new Scan(switchReports?Path.Combine(reports,"Switches"):reports,firmware.Text.Trim(),mode,capture.Checked,call,((IProgress<Update>)progress).Report,Uncover);
            last=null;active=run;
            families.Value=models.Value=0;
            counts.Text="Checking the starting panel…";
            blockLabel.Text="Overall progress";modelLabel.Text="Current block";
            current.Text="Checking AM4-Edit and disposable preset…";
            RefreshButtons();
            try{
                await Task.Factory.StartNew(run.Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                last=run;
            } finally {
                active=null;
                models.Style=ProgressBarStyle.Continuous;
                current.Text="Idle. Reload the disposable preset without saving.";
                if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            }
        }catch(OperationCanceledException){Note("Stopped. Check reports and reload the scratch preset without saving.");}
        catch(Exception ex){Note("Stopped. "+ex.Message+" Keep outputs muted. Discard changes without saving.");}
        finally{RefreshButtons();}
    }
    internal async void Smoke()
    {
        Check(Visible && buttons.Count==12 && !buttons["Switches"].Enabled && !buttons["Check"].Enabled && !buttons["Full"].Enabled && !buttons["Resume"].Enabled && !buttons["Stop"].Enabled,"Unsafe initial state.");
        firmware.Text="fixture";
        Check(!buttons["Full"].Enabled,"Missing mute acknowledgement.");
        muted.Checked=true;
        Check(buttons["Switches"].Enabled && buttons["Check"].Enabled && buttons["Full"].Enabled && buttons["Type"].Enabled && buttons["Resume"].Enabled,"Scan controls unavailable.");
        muted.Checked=false;
        Check(!buttons["Switches"].Enabled && !buttons["Type"].Enabled && !buttons["Full"].Enabled,"Stale acknowledgement.");
        IntPtr handle=Handle;
        await Task.Run(()=>Editor.ReadTestWindow(handle));
        SmokePassed=true;Close();
    }
}
