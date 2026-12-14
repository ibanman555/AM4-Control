using System.Runtime.InteropServices;
using System.Windows.Automation;
using E=System.Windows.Automation.AutomationElement;
using P=System.Windows.Point;
using static Guard;

partial class Editor
{
    public bool PickerUncertain {get;private set;}
    public bool AllowReplacement {get;set;}
    void Trace(string message)=>report?.Invoke(message);
    void CancelPoint(){if(stopped?.Invoke()==true)throw new OperationCanceledException();}
    static void Recheck(View v,bool checkModel=true)
    {
        string preset=$"{(char)('A'+v.Preset/4)}{1+v.Preset%4}:";
        Check(v.Root.Current.ProcessId==v.Pid && v.PresetPeer.Current.Name==preset &&
            v.ScenePeer.Current.Name==v.Scene && On(v.ScenePeer),"Preset or scene changed before selection.");
        for(int i=0;i<4;i++) {
            var tile=v.Tiles[i];
            Check(tile.Current.ProcessId==v.Pid && tile.Current.Name==Name(tile),"Scratch grid changed before selection.");
        }
        if(v.Family!=""){
            Check(v.Selected==v.Slot && Selectable(v.Tiles[v.Slot])?.Current.IsSelected==true &&
                v.ChannelPeer!=null && v.ChannelPeer.Current.Name==v.Channel && On(v.ChannelPeer),"Slot or channel no longer active.");
            if(checkModel && v.Model!="")Check(v.ModelButton?.Current.Name==v.Model,"Model changed before selection.");
        }
    }
    // The mapper window can cover the editor. Move only our own UI, never Edit.
    // Never post through an overlay. A fresh hit on the exact peer is mandatory.
    (int X,int Y) Hit(E node,string role)
    {
        string id=Id(node);
        for(int pass=0;pass<2;pass++){
            var c=node.Current;var r=c.BoundingRectangle;
            Check(c.ProcessId==start.Pid && c.IsEnabled && !c.IsOffscreen && !r.IsEmpty,"Inactive "+role+" target.");
            bool self=false,foreign=false;
            var points=new List<(double,double)>{(.50,.50),(.50,.28),(.50,.70),(.30,.50),(.70,.50)};
            var owners=new HashSet<string>();
            if(role is "Off / On" or "Out Boost"){
                if(node.TryGetClickablePoint(out var pt) && r.Contains(pt))
                    points.Insert(0,((pt.X-r.Left)/r.Width,(pt.Y-r.Top)/r.Height));
                // The caption is included in the switch rectangle. Prefer
                // the switch body, still subject to the same hit test.
                points.Insert(0,(.50,.70));
                foreach(double y in new[]{.37,.44,.56,.63,.78,.84})
                    foreach(double x in new[]{.50,.42,.58})points.Add((x,y));
            }
            foreach(var (u,v) in points){
                int x=checked((int)Math.Round(r.Left+u*r.Width)),y=checked((int)Math.Round(r.Top+v*r.Height));
                var hit=E.FromPoint(new P(x,y));
                if(hit==null)continue;
                if(hit.Current.ProcessId==Environment.ProcessId){self=true;continue;}
                if(hit.Current.ProcessId!=start.Pid){foreign=true;continue;}
                if(points.Count>5)owners.Add(hit.Current.ControlType.ProgrammaticName.Split('.').Last()+" "+hit.Current.BoundingRectangle.ToString(Inv));
                for(int level=0;hit!=null && level<20 && hit.Current.ProcessId==start.Pid;level++){
                    if(Id(hit)==id && node.Current.BoundingRectangle==r)return (x,y);
                    hit=TreeWalker.RawViewWalker.GetParent(hit);
                }
            }
            if(self && pass==0 && uncover!=null) {
                Trace("Moving the mapper out of the way for "+role+".");
                uncover();Thread.Sleep(260);continue;
            }
            if(owners.Count>0)Trace($"{role} bounds {r.ToString(Inv)}. Edit hit regions {string.Join(", ",owners.Take(6))}.");
            string reason=self?"Mapper overlaps Edit.":foreign?"Another window covers Edit.":"An Edit overlay or a different control owns the target.";
            throw new InvalidOperationException($"{role} hit test failed. {reason} No input sent.");
        }
        throw new InvalidOperationException("Unconfirmed target.");
    }
    void Target(E node,string op,int direction=0)
    {
        var (x,y)=Hit(node,op);
        rpc(new{op,pid=start.Pid,x,y,direction});
    }

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd,ref System.Drawing.Point point);
    [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp);

    // The anonymous JUCE grid has no selection pattern. Restrict the click
    // pair to its actual window, at a fresh, verified client coordinate.
    // No global input, cursor movement, foreground manipulation or keystrokes.
    void LocalClick(View v,E node,bool slotMenu,string role=null,bool restoring=false)
    {
        var (x,y)=Hit(node,role??(slotMenu?"slot menu":"TYPE cell"));
        Recheck(v);
        if(!restoring)CancelPoint();
        var p=new System.Drawing.Point(x,y);
        var hwnd=WindowFromPoint(p);
        GetWindowThreadProcessId(hwnd,out int pid);
        var main=new IntPtr(v.Root.Current.NativeWindowHandle);
        Check(hwnd!=IntPtr.Zero && main!=IntPtr.Zero && pid==v.Pid && GetAncestor(hwnd,3)==GetAncestor(main,3) &&
            node.Current.ProcessId==pid && node.Current.BoundingRectangle.Contains(x,y) &&
            ScreenToClient(hwnd,ref p) && p.X is >=0 and <=32767 && p.Y is >=0 and <=32767,
            "Edit target moved. No click issued.");
        var lp=new IntPtr((p.Y<<16)|p.X);
        uint down=slotMenu?0x204u:0x201u;
        Check(PostMessage(hwnd,down,new IntPtr(slotMenu?2:1),lp) && PostMessage(hwnd,down+1,IntPtr.Zero,lp),
            "Edit did not accept the selection.");
    }

    sealed record Surface(Peer[] Peers,Dictionary<string,E> Nodes,Dictionary<string,string> Windows)
    {
        public E Get(Peer p)=>Nodes[p.Id];
    }
    Surface Inspect(bool geometry=false)
    {
        var items=new Dictionary<string,E>();
        var windows=new Dictionary<string,string>();
        var peers=new List<Peer>();
        var filter=new PropertyCondition(E.ProcessIdProperty,start.Pid);
        foreach(E win in E.RootElement.FindAll(TreeScope.Children,filter)){
            E[] all;string window;
            try{window=Id(win);using(Request().Activate())all=Descendants(win);}
            catch(ElementNotAvailableException){continue;}
            foreach(var el in all){
                try {
                    var c=el.Cached;
                    if(c.ProcessId!=start.Pid)continue;
                    // Structural peers carry the unclipped dimensions of the TYPE
                    // canvas. They are never themselves a selection authority.
                    string name=geometry?Name(el).Trim():Name(el);
                    if(geometry && c.ControlType==ControlType.Button && c.AutomationId=="btnClose" && name=="")name="btnClose";
                    bool structure=geometry && (c.ControlType==ControlType.Custom || c.ControlType==ControlType.ListItem ||
                        c.ControlType==ControlType.ScrollBar || c.ControlType==ControlType.Edit ||
                        name is "Filter by Color" or "Cab Lock" or "btnClose" or "Close");
                    if((c.IsOffscreen || !c.IsEnabled) && !structure)continue;
                    if(c.ControlType==ControlType.ListItem && !c.IsEnabled)continue;
                    var b=c.BoundingRectangle;
                    if(b.IsEmpty || b.Width<=0 || b.Height<=0)continue;
                    string id=Id(el);
                    if(!items.TryAdd(id,el)){
                        if(windows[id]!=window)windows[id]="";
                        continue;
                    }
                    windows.Add(id,window);
                    peers.Add(new(id,c.ControlType.ProgrammaticName.Split('.').Last(),name,
                        new RectangleF((float)b.Left,(float)b.Top,(float)b.Width,(float)b.Height)));
                }catch(ElementNotAvailableException){}
            }
        }
        return new(peers.ToArray(),items,windows);
    }
    static bool IsChoice(Peer r) => r.Name!="" && r.Kind is "ListItem" or "MenuItem" or "TreeItem" or "Button" or "RadioButton" or "DataItem";
    static string Parent(E node)=>Id(TreeWalker.ControlViewWalker.GetParent(node));
    static Peer[] NewChoices(Surface before,Surface after)=>after.Peers.Where(r=>IsChoice(r) &&
        (!before.Nodes.TryGetValue(r.Id,out var old) || Name(old)!=r.Name)).ToArray();
    void Choose(Surface popup,Peer row)
    {
        var node=popup.Get(row);
        Check(node.Current.ProcessId==start.Pid && node.Current.Name==row.Name &&
            !node.Current.IsOffscreen && node.Current.IsEnabled,"Selection changed before choosing.");
        if(Invoke(node) is {} invoke)invoke.Invoke();
        else Select(node);
    }
}
