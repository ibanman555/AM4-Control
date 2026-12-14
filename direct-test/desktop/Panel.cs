using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics;
using U = System.Windows.Automation;
using E = System.Windows.Automation.AutomationElement;
using T = System.Windows.Automation.ControlType;
using R = System.Windows.Rect;
using static Guard;

static class Guard
{
    public static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
}

record Knob(string Name, string Kind, string Value, string Id, bool Enabled, int Side=0,
    double? Min=null, double? Max=null, double? Raw=null, E Node=null, double X=0, double Row=0)
{
    public string Key => $"{Name}|{Kind}|{Side}";
    public string Layout => $"{Name}#{Side}";
    public bool Same(Knob other) => Value==other.Value && Raw.HasValue==other.Raw.HasValue &&
        (!Raw.HasValue || Math.Abs(Raw.Value-other.Raw.Value)<0.000001);
}

sealed class View
{
    public int Pid, Preset, Slot, Selected=-1;
    public string Scene="", Channel="", Identity="", Model="", Page="", EditVersion="";
    public string[] Blocks = {"","","",""};
    public E Root, ModelButton, PresetPeer, ScenePeer, ChannelPeer;
    public E[] Tiles = new E[4];
    public R Anchor;
    public Dictionary<string,E> Pages = new();
    public Knob[] Items = [];
    public string Family => Blocks[Slot];
    public string Target => $"{Pid}|{Preset}|{Scene}|{Slot}|{Selected}|{Family}|{Identity}|{Channel}";
    public string Context => $"{Target}|{Model}|{Page}";
    public string Catalog(Knob p) => $"{Family}|{Model}|{Page}|{p.Key}";
    public void CheckScratch(View start, bool loose)
    {
        Check(Pid==start.Pid && Preset==start.Preset && Scene==start.Scene &&
              Slot==start.Slot && Blocks.Where((b,i)=>i!=Slot && b!="").Count()==0,
              "Editor, preset, scene or active slot changed.");
        if (!loose)
            Check(Selected==Slot && Family!="" && Editor.Families.ContainsKey(Family) &&
                  Regex.IsMatch(Channel,"^[A-D]$") && Identity.EndsWith("1"+Channel,StringComparison.Ordinal) &&
                  Page!="", "Unconfirmed selection, channel or page.");
    }
    public Knob Find(Knob p, bool sameId=true)
    {
        var hits=Items.Where(x=>x.Key==p.Key).ToArray();
        Check(hits.Length==1 && hits[0].Enabled && (!sameId || hits[0].Id==p.Id),
              "Missing, disabled, ambiguous or replaced control.");
        return hits[0];
    }
}

// The UIA reader runs on one MTA worker. It never inspects or drives the mapper window.
sealed partial class Editor(Func<object,JsonElement> rpc,Action<string> report=null,Action uncover=null,Func<bool> stopped=null)
{
    public static readonly Dictionary<string,string> Families = new(){
        ["AMP"]="Amp",["CHO"]="Chorus",["CMP"]="Compressor",["DLY"]="Delay",["DRV"]="Drive",
        ["ENH"]="Enhancer",["FIL"]="Filter",["FLG"]="Flanger",["GTE"]="Gate/Expander",["GEQ"]="Graphic EQ",
        ["NAM"]="NAM",["PEQ"]="Parametric EQ",["PHR"]="Phaser",["PIT"]="Pitch",["REV"]="Reverb",
        ["ROT"]="Rotary",["TRM"]="Tremolo/Panner",["VOL"]="Volume/Pan",["WAH"]="Wahwah"};
    static readonly string[] EditNames = ["AM4-Edit","AM4 Edit","AM4-Editor","AM4-Edit-x64"];
    public static string Block(string label)
    {
        if (Regex.IsMatch(label,@"^<?(Empty|No Effect|None)>?(?:\s*,.*)?$",RegexOptions.IgnoreCase)) return "";
        foreach (var (code,longName) in Families) {
            string name=code=="WAH"?"Wah(?:wah)?":Regex.Escape(longName.Split('/')[0]);
            if (Regex.IsMatch(label,$@"(?<![A-Za-z])({code}|{name})(?![A-Za-z])",RegexOptions.IgnoreCase)) return code;
        }
        return label;
    }
    static HashSet<string> ReadModels()
    {
        byte[] bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"amp-controls.json"));
        Check(Sha(bytes)=="11547E80301C1601A0A61A6E74E3DF211275D2C5107695BBDB910F62AA747E5E","Amp catalog integrity check failed.");
        using var doc=JsonDocument.Parse(bytes);
        return doc.RootElement.EnumerateObject().Select(x=>x.Name).ToHashSet();
    }
    internal readonly HashSet<string> Models=ReadModels();
    static U.CacheRequest Request()
    {
        var cache=new U.CacheRequest();
        foreach (var p in new[]{E.NameProperty,E.IsOffscreenProperty,E.ControlTypeProperty,E.IsEnabledProperty,E.ProcessIdProperty,
                               E.BoundingRectangleProperty,E.LabeledByProperty,E.AutomationIdProperty}) cache.Add(p);
        return cache;
    }
    // Exercise the deployed automation stack against our own test window only.
    // This also catches missing UIAutomation client providers in the publish folder.
    internal static void ReadTestWindow(IntPtr handle)
    {
        Check(Thread.CurrentThread.GetApartmentState()==ApartmentState.MTA,"UI Automation must run on the worker.");
        var root=E.FromHandle(handle);
        Check(root.Current.ProcessId==Environment.ProcessId,"Unexpected test window owner.");
        E[] nodes;
        using(Request().Activate()) nodes=Descendants(root);
        Check(nodes.Any(e=>IsButton(e) && Name(e)=="Scan Selected Type" && !e.Cached.IsEnabled) &&
              nodes.Any(e=>IsButton(e) && Name(e)=="Open Reports" && e.Cached.IsEnabled),"UI Automation control state.");
    }
    static P Pattern<P>(E el,U.AutomationPattern what) where P:class =>
        el.TryGetCurrentPattern(what,out var obj)?obj as P:null;
    static U.TogglePattern Toggle(E el) => Pattern<U.TogglePattern>(el,U.TogglePattern.Pattern);
    static U.RangeValuePattern Range(E el) => Pattern<U.RangeValuePattern>(el,U.RangeValuePattern.Pattern);
    static U.ValuePattern Value(E el) => Pattern<U.ValuePattern>(el,U.ValuePattern.Pattern);
    static U.InvokePattern Invoke(E el) => Pattern<U.InvokePattern>(el,U.InvokePattern.Pattern);
    static U.SelectionItemPattern Selectable(E el) => Pattern<U.SelectionItemPattern>(el,U.SelectionItemPattern.Pattern);
    static bool On(E el) => Toggle(el)?.Current.ToggleState==U.ToggleState.On;
    static string Id(E el) => string.Join(".",el.GetRuntimeId());
    static R Bounds(E el) => el.Cached.BoundingRectangle;
    static string Name(E el) => el.Cached.Name??"";
    static bool IsButton(E el) => el.Cached.ControlType==T.Button && Name(el)!="";
    static E[] Descendants(E el) => el.FindAll(U.TreeScope.Descendants,U.Condition.TrueCondition).Cast<E>().ToArray();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    readonly Dictionary<string,Knob[]> slots = new();
    View start;
    long startTicks;
    public View Initial()
    {
        var s=Read(true);
        start=s;
        return s;
    }
    public View Read(bool loose=false)
    {
        Check(!PickerUncertain,"A picker did not close. Scan stopped before another operation.");
        var processes=EditNames.SelectMany(n=>Process.GetProcessesByName(n)).ToArray();
        var v=new View();
        try {
            var candidates=processes.Where(p=>p.MainWindowHandle!=IntPtr.Zero).ToArray();
            Check(candidates.Length==1 && !IsIconic(candidates[0].MainWindowHandle),"Open one AM4-Edit window and keep FX Edit visible.");
            var proc=candidates[0];
            v.Pid=proc.Id;
            if (start==null) startTicks=proc.StartTime.Ticks;
            Check(startTicks==proc.StartTime.Ticks,"Editor restarted.");
            v.EditVersion=start?.EditVersion??proc.MainModule.FileVersionInfo.ProductVersion;
            Check(!string.IsNullOrWhiteSpace(v.EditVersion),"Cannot confirm Edit version.");
            v.Root=E.FromHandle(proc.MainWindowHandle);
            Check(v.Root.Current.ProcessId==v.Pid,"Editor owner changed.");
        } finally { foreach(var p in processes) p.Dispose(); }
        E[] nodes;
        using(Request().Activate()) nodes=Descendants(v.Root).Where(e=>!e.Cached.IsOffscreen).ToArray();
        Check(!nodes.Any(e=>Name(e)=="btnClose" && IsButton(e)) || !nodes.Any(e=>Name(e)=="Filter by Color" && IsButton(e)),
            "An Edit TYPE picker is still visible. No parameter changes attempted.");
        var buttons=nodes.Where(IsButton).ToArray();
        var fx=nodes.SingleOrDefault(e=>Name(e)=="FX Edit");
        Check(fx!=null && !Bounds(fx).IsEmpty,"Show FX Edit.");
        v.Anchor=Bounds(fx);
        Check(Toggle(fx)?.Current.ToggleState!=U.ToggleState.Off,"Select FX Edit.");
        var presets=nodes.Where(e=>e.Cached.ControlType==T.Edit).Select(e=>Name(e)).Where(n=>Regex.IsMatch(n,@"^[A-Z][1-4]:$")).ToArray();
        Check(presets.Length==1,"No unique scratch preset.");
        v.PresetPeer=nodes.Single(e=>e.Cached.ControlType==T.Edit && Name(e)==presets[0]);
        v.Preset=4*(presets[0][0]-'A')+presets[0][1]-'1';
        var scene=buttons.Where(e=>Regex.IsMatch(Name(e),"^S[1-4]$") && Bounds(e).Bottom<=v.Anchor.Top && On(e)).ToArray();
        Check(scene.Length==1,"No unique active scene.");
        v.ScenePeer=scene[0];v.Scene=Name(scene[0]);
        foreach(var e in nodes.Where(e=>e.Cached.ControlType==T.RadioButton && Bounds(e).Bottom<=v.Anchor.Top)){
            var m=Regex.Match(Name(e),@"^Grid row 0 column ([0-3]):\s*(.*)$");
            if(!m.Success) continue;
            int n=int.Parse(m.Groups[1].Value,Inv);
            var sel=Selectable(e);
            Check(v.Tiles[n]==null && sel!=null,"Cannot identify a unique grid.");
            v.Tiles[n]=e;
            string label=m.Groups[2].Value.Trim();
            v.Blocks[n]=Block(label);
            if(v.Blocks[n]!="" && sel.Current.IsSelected) {
                v.Selected=n;
                v.Identity=label.Split(',')[0].Trim();
            }
        }
        Check(v.Tiles.All(e=>e!=null),"Expected all four top grid tiles.");
        int occupied=Array.FindIndex(v.Blocks,b=>b!="");
        v.Slot=start?.Slot??Math.Max(0,occupied);
        v.CheckScratch(start??v,true);
        Check(v.Family=="" || Families.ContainsKey(v.Family),"Unrecognized block. Use a disposable preset with zero or one known block.");
        if(v.Selected>=0) {
            var channel=buttons.Where(e=>Regex.IsMatch(Name(e),"^[A-D]$") &&
                Bounds(e).Top>=v.Anchor.Bottom && Bounds(e).Right<v.Anchor.Left && On(e)).ToArray();
            if(channel.Length==1){v.ChannelPeer=channel[0];v.Channel=Name(channel[0]);}
            var labels=nodes.Where(e=>e.Cached.ControlType==T.Text && Name(e)=="TYPE" && !Bounds(e).IsEmpty).ToArray();
            if(labels.Length==1) {
                var l=Bounds(labels[0]);
                var near=buttons.Where(e=>{
                    var r=Bounds(e);
                    return !r.IsEmpty && r.Width>=l.Width*.8 && Math.Abs(r.Left-l.Left)<=Math.Max(12,l.Height)
                        && Math.Abs(r.Top-l.Bottom)<=Math.Max(12,l.Height*.65) && r.Right<v.Anchor.Left;
                }).ToArray();
                if(near.Length==1)v.ModelButton=near[0];
            }
            if(v.Family=="AMP" && (v.ModelButton==null || !Models.Contains(Name(v.ModelButton)))) {
                var known=buttons.Where(e=>Models.Contains(Name(e)) && Bounds(e).Right<v.Anchor.Left &&
                    Bounds(e).Top>=v.Anchor.Bottom).ToArray();
                if(known.Length==1)v.ModelButton=known[0];
            }
            if(v.ModelButton!=null)v.Model=Name(v.ModelButton);
            var active=new List<string>();
            foreach(var b in buttons){
                var r=Bounds(b);
                if(r.Top<v.Anchor.Bottom || r.Left>v.Anchor.Left || r.Right<=v.Anchor.Left || Toggle(b)==null || Invoke(b)==null)continue;
                Check(v.Pages.TryAdd(Name(b),b),"Ambiguous section buttons.");
                if(On(b))active.Add(Name(b));
            }
            if(v.Pages.Count==0)v.Page="__single__";
            else if(active.Count==1)v.Page=active[0];
            if(v.Page!="")v.Items=ReadKnobs(v,nodes);
        }
        v.CheckScratch(start??v,loose);
        return v;
    }
static bool Pitch(string name) => Regex.IsMatch(name,@"^(?:Tempo [1-4]|Key|Scale|Pitch Tracking)$");
    static string PitchLabel(E[] nodes,R r,string label,string val)
    {
        if(!Pitch(label)) {
            var hits=nodes.Where(e=>{
                var lr=Bounds(e);
                var dy=r.Top-lr.Bottom;
                return dy>=-2 && dy<=Math.Max(30,2*lr.Height) &&
                    Math.Abs((r.Left+r.Width/2)-(lr.Left+lr.Width/2))<=Math.Max(8,.25*lr.Width);
            }).Select(Name).ToArray();
            if(hits.Length!=1)return null;
            label=hits[0];
        }
        string pattern=label switch{
            "Key"=>@"^[A-G](?:#|b)?(?:/[A-G](?:#|b)?)?$",
            "Scale"=>@"^[A-Za-z][A-Za-z0-9 ()/#+.-]{2,60}$",
            "Pitch Tracking"=>"^(Notes|Chords)$",
            _=>@"^(None|[0-9]+[ /().A-Za-z0-9-]*)$"
        };
        return label!=val && Regex.IsMatch(val,pattern)?label:null;
    }

    static Knob ParseControl(E e,E[] pitch)
    {
        var c=e.Cached;
        var r=Bounds(e);
        var type=c.ControlType;
        string name=(c.LabeledBy?.Current.Name??Name(e)).Trim(), val,kind;
        if(name=="" && pitch==null)return null;
        var range=Range(e);var toggle=Toggle(e);var vp=Value(e);
        var caption=Regex.Match(Name(e),@"^(.+?):\s*(.+?)(?:,\s*Modifier\s+(?:Enabled|Disabled))?$",RegexOptions.IgnoreCase);
        var mayChoose=type==T.ComboBox || type==T.Button;
        if(pitch!=null && mayChoose && !caption.Success && toggle==null) {
            val=Name(e).Trim();
            if((val=="" || val==name) && !string.IsNullOrEmpty(vp?.Current.Value)) val=vp.Current.Value.Trim();
            var label=PitchLabel(pitch,r,c.LabeledBy!=null?name:"",val);
            if(label!=null)return new(label,"choice",val,Id(e),c.IsEnabled,Node:e,X:r.Left,Row:Math.Round(r.Top/12));
        }
        if(caption.Success && ((type==T.Slider && (range==null || range.Current.IsReadOnly)) || type==T.CheckBox || mayChoose)){
            name=caption.Groups[1].Value.Trim();val=caption.Groups[2].Value.Trim();
            kind=type==T.Slider?"knob":type==T.CheckBox?"toggle":"choice";
        } else if(range!=null && !range.Current.IsReadOnly) {
            kind="range";val=range.Current.Value.ToString("0.##",Inv);
            if(!string.IsNullOrEmpty(vp?.Current.Value))val=vp.Current.Value;
        } else if(toggle!=null && type!=T.TabItem) {
            kind="toggle";val=toggle.Current.ToggleState.ToString();
        } else if(type==T.ComboBox){
            var selection=Pattern<U.SelectionPattern>(e,U.SelectionPattern.Pattern)?.Current.GetSelection();
            if(selection?.Length!=1)return null;
            kind="choice";val=selection[0].Current.Name;
        } else if(vp!=null && !vp.Current.IsReadOnly && Regex.IsMatch(vp.Current.Value,@"^\s*(-?\d+(?:\.\d+)?)\s*$")){
            kind="number";val=vp.Current.Value;
        } else return null;
        name=Regex.Replace(name,@"[:,]\s*-?\d+(?:\.\d+)?(?:\s*\w+)?$","").Trim();
        if(name=="")return null;
        return new(name,kind,val,Id(e),c.IsEnabled,0,range?.Current.Minimum,range?.Current.Maximum,
            range?.Current.Value,e,r.Left,Math.Round(r.Top/12));
    }
    static bool RemoveSelector(Knob p)
    {
        static string Flat(string s)=>Regex.Replace(s,@"[^a-zA-Z0-9]","").ToLowerInvariant();
        return p.Kind=="choice" && (Regex.IsMatch(Flat(p.Name),@"^(\d+|cab[12]?|mic[12]?|(?:dynacab)?[12]?(?:cab|mic)|cab[12](?:cab|mic)|ir[12]?)$") ||
              Regex.IsMatch(Flat(p.Value),"^(condenser|ribbon|dynamic[12])$"));
    }
    internal Knob[] Arrange(View v,List<Knob> found)
    {
        bool cab=v.Family=="AMP" && (v.Page=="Cab" || new[]{"Mic Distance","Pan","High Cut"}.All(n=>found.Any(q=>q.Name==n)));
        if(cab) found.RemoveAll(RemoveSelector);
        var span=found.Where(q=>q.Name=="Level").Select(q=>q.X-v.Anchor.Left).DefaultIfEmpty(0).Max();
        var groups=found.OrderBy(q=>q.Name is "Bypass" or "Level").ThenBy(q=>q.Row).ThenBy(q=>q.X)
            .Select(q=>{
                double f=cab && span>0 ? (q.X-v.Anchor.Left)/span:0;
                return q with{ Side=f is >=.08 and <=.49 ? 1:f is >=.55 and <=.91 ? 2:0 };
            }).GroupBy(q=>q.Layout).ToArray();
        // Duplicate captions that cannot be disambiguated by side are never writable.
        var items=groups.Select(g=>g.Count()==1?g.First():g.First() with{ Enabled=false,Node=null }).ToList();
        if(slots.TryGetValue(v.Context,out var prior)){
            var fresh=items.ToDictionary(x=>x.Layout);
            var old=prior.Select(x=>x.Layout).ToHashSet();
            var added=items.Where(x=>!old.Contains(x.Layout)).ToList();
            if(added.Count==0 || prior.All(x=>fresh.ContainsKey(x.Layout)))
                items=prior.Select(x=>fresh.GetValueOrDefault(x.Layout,x)).Concat(added).ToList();
        }
        if(slots.Count>=128 && !slots.ContainsKey(v.Context))slots.Clear();
        slots[v.Context]=items.Select(x=>x with{ Enabled=false,Node=null }).ToArray();
        return items.ToArray();
    }
    Knob[] ReadKnobs(View v,E[] nodes)
    {
        var below=nodes.Where(e=>!Bounds(e).IsEmpty && Bounds(e).Top>=v.Anchor.Bottom && Bounds(e).Left>=v.Anchor.Left).ToArray();
        var pitch=v.Family=="PIT"?below.Where(e=>e.Cached.ControlType==T.Text && Pitch(Name(e))).ToArray():null;
        var controls=new List<Knob>();
        foreach(var e in below){
            try { if(ParseControl(e,pitch) is {} p)controls.Add(p); }
            catch(U.ElementNotAvailableException) when(!e.Cached.IsEnabled) { }
        }
        return Arrange(v,controls);
    }
}
