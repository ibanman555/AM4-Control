using U=System.Windows.Automation;
using static Guard;

record TypePlan(string[] Names,GridShape Grid)
{
    public bool IsGrid => Grid!=null;
    public int Count => IsGrid?Grid.Columns*Grid.Rows:Names.Length;
}

partial class Editor
{
    record Popup(Surface State,GridShape Grid,Peer[] Rows);
    readonly Dictionary<(string,string),(GridShape Board,Cell Cell)> visited=new();

    static Peer[] NamedRows(Surface surface,Peer[] choices,string current)
    {
        var matches=choices.Where(r=>r.Name==current).ToArray();
        if(matches.Length>1)matches=matches.Where(r=>Selectable(surface.Get(r))?.Current.IsSelected==true).ToArray();
        if(matches.Length!=1)return [];
        var row=matches[0];
        var parent=Parent(surface.Get(row));
        return choices.Where(x=>x.Kind==row.Kind && Parent(surface.Get(x))==parent).ToArray();
    }
    static bool Marker(Peer p)=>p.Kind=="Button" && p.Name is "btnClose" or "Filter by Color";
    bool checking;
    static bool Picker(Surface s)=>s.Peers.Any(Marker);
    void Describe(Surface before,Surface after)
    {
        var added=after.Peers.Where(p=>!before.Nodes.ContainsKey(p.Id)).ToArray();
        Trace($"TYPE panel added {added.Length} peers, {added.Count(p=>Models.Contains(p.Name))} exact AMP labels.");
        // Bound the report. Keep only known labels and short button names
        // inside the new picker. Omit editable text and unrelated windows.
        foreach(var g in added.GroupBy(p=>(p.Kind,p.Box.Width,p.Box.Height)).OrderByDescending(g=>g.Count()).Take(42)){
            var p=g.First();
            var node=after.Get(p).Cached;
            string label=p.Kind=="Edit"?(p.Name==""?"blank":"occupied"):
                Models.Contains(p.Name) || p.Kind=="Button" && p.Name.Length<=34?p.Name:
                p.Name.Length==0?"blank":"named";
            string aid=node.AutomationId??"";
            if(aid.Length>36 || aid.Any(c=>!char.IsLetterOrDigit(c) && c!='_'))aid="other";
            Trace($"{g.Count()} x {p.Kind} {p.Box.Width}x{p.Box.Height} at {p.Box.X},{p.Box.Y} [{label}] id={aid} enabled={node.IsEnabled} offscreen={node.IsOffscreen}");
        }
    }
    Peer[] PopupRows(Surface before,Surface now,View source)
    {
        var close=GridShape.CloseButton(now.Peers);
        if(source.Family!="AMP" || close==null || before.Nodes.ContainsKey(close.Id))return [];
        var filter=now.Peers.Single(p=>p.Kind=="Button" && p.Name=="Filter by Color" && p.Box.Right<close.Box.Left &&
            Math.Abs(p.Box.Top-close.Box.Top)<p.Box.Height);
        var inputs=now.Peers.Where(p=>p.Kind=="Edit" && p.Box.Left>filter.Box.Right && p.Box.Right<close.Box.Left &&
            Math.Abs(p.Box.Top-filter.Box.Top)<filter.Box.Height*.6 && p.Box.Width>3*filter.Box.Height).ToArray();
        if(inputs.Length!=1 || inputs[0].Name!="")return [];
        var rows=GridShape.CatalogRows(now.Peers.Where(p=>!before.Nodes.ContainsKey(p.Id) &&
            p.Box.Top>=filter.Box.Bottom && p.Box.Height<2*filter.Box.Height),Models,source.Model);
        if(rows.Length==0)return [];
        var live=now.Get(rows.First(p=>p.Name==source.Model));
        if(Invoke(live)==null && Selectable(live)==null)return [];
        return NamedRows(now,rows,source.Model).Length==rows.Length?rows:[];
    }
    void CloseType(Surface before,View source,Popup popup,bool acted)
    {
        // Close only the picker opened here. Never send Escape, click outside
        // the editor or choose a different row to dismiss a popup.
        if(acted)Thread.Sleep(320);
        var after=Inspect(true);
        var close=GridShape.CloseButton(after.Peers);
        if(close!=null && !before.Nodes.ContainsKey(close.Id)){
            var button=after.Get(close);
            var head=after.Peers.Single(x=>x.Kind=="Button" && x.Name=="Filter by Color" &&
                x.Box.Right<close.Box.Left && Math.Abs(x.Box.Top-close.Box.Top)<x.Box.Height);
            if(close.Name=="Close" || Name(button).Trim()=="")
                Check(!before.Nodes.ContainsKey(head.Id) && Parent(button)==Parent(after.Get(head)) &&
                      close.Box.Width<=head.Box.Height*2,"Unrelated close control.");
            Check(button.Current.ProcessId==start.Pid && button.Current.IsEnabled && !button.Current.IsOffscreen &&
                  button.Current.BoundingRectangle==Bounds(button) && button.Current.Name==Name(button) &&
                  (button.Current.Name.Trim() is "Close" or "btnClose" || button.Current.AutomationId=="btnClose"),
                  "Unconfirmed TYPE close button.");
            var action=Invoke(button);
            Check(action!=null,"No close action for TYPE.");
            action.Invoke();
        } else if(!checking && !acted && popup?.Rows is {Length:>0}){
            var same=popup.Rows.Where(p=>p.Name==source.Model && after.Nodes.ContainsKey(p.Id)).ToArray();
            if(same.Length==1){Recheck(source);Choose(after,same[0]);}
        } else if(!acted && source.ModelButton!=null &&
            Pattern<U.ExpandCollapsePattern>(source.ModelButton,U.ExpandCollapsePattern.Pattern) is {} box &&
            box.Current.ExpandCollapseState==U.ExpandCollapseState.Expanded)box.Collapse();
        else if(!acted && (popup==null || checking))throw new InvalidOperationException("Could not prove that the TYPE selector closed. No block change attempted.");
        var owned=popup?.Rows.Select(x=>x.Id).ToHashSet()??new HashSet<string>();
        for(int i=0;i<9;i++){
            Thread.Sleep(85);
            var now=Inspect(true);
            if(!now.Peers.Any(Marker) && !now.Peers.Any(x=>owned.Contains(x.Id)) &&
                !NewChoices(before,now).Any(x=>x.Kind is "MenuItem" or "ListItem" or "TreeItem" or "DataItem" &&
                    !x.Name.StartsWith("Row ",StringComparison.Ordinal))){
                PickerUncertain=false;
                return;
            }
        }
        throw new InvalidOperationException("TYPE picker still visible. No block switch or parameter write will follow.");
    }
    T WithType<T>(View source,Func<Popup,T> body,bool select)
    {
        var node=source.ModelButton;
        Check(node!=null && source.Model!="" && node.Current.Name==source.Model && node.Current.IsEnabled &&
            node.Current.ProcessId==start.Pid && !node.Current.IsOffscreen,"Missing live TYPE selector.");
        var before=Inspect(true);
        Check(!before.Peers.Any(Marker),"An existing TYPE picker is open.");
        Recheck(source);
        var invoke=Invoke(node);
        var expand=Pattern<U.ExpandCollapsePattern>(node,U.ExpandCollapsePattern.Pattern);
        Check(invoke!=null || expand!=null,"No TYPE picker pattern.");
        Popup popup=null;bool acted=false;
        PickerUncertain=true;
        try {
            if(invoke!=null)invoke.Invoke();else expand.Expand();
            int newCount=0;
            bool appeared=false;
            Surface last=before;
            for(int n=0;n<16;n++){
                Thread.Sleep(n==0?240:110);
                var now=last=Inspect(true);
                appeared|=now.Peers.Any(p=>Marker(p) || !before.Nodes.ContainsKey(p.Id));
                var grid=GridShape.Match(now.Peers,source.Family);
                if(grid!=null){
                    Check(!grid.Filtered,"TYPE search is filtered. Filtered cells were skipped.");
                    popup=new(now,grid,[]);
                    break;
                }
                if(Picker(now)){
                    if(n>=2){
                        var names=PopupRows(before,now,source);
                        if(names.Length!=0){popup=new(now,null,names);break;}
                    }
                    continue;
                }
                var choices=NewChoices(before,now);
                newCount=choices.Length;
                var rows=NamedRows(now,choices,source.Model);
                if(rows.Length>0){popup=new(now,null,rows);break;}
                if(!checking && n==7 && !appeared && invoke!=null && node.Current.Name==source.Model &&
                    now.Nodes.ContainsKey(Id(node)) && now.Nodes.Count==before.Nodes.Count){
                    Trace("TYPE invoke left the panel unchanged. Checking the model button before one local activation.");
                    LocalClick(source,node,false,"TYPE selector");
                }
            }
            if(checking || popup==null)Describe(before,last);
            if(popup==null){
                var sizes=last.Peers.Where(p=>p.Kind=="Custom" && p.Name=="" && !before.Nodes.ContainsKey(p.Id))
                    .GroupBy(p=>(p.Box.Width,p.Box.Height)).OrderByDescending(g=>g.Count()).Take(10)
                    .Select(g=>$"{g.Key.Width}x{g.Key.Height} ({g.Count()})");
                Trace($"{source.Family} TYPE unrecognized. {newCount} named choices. Peers {before.Peers.Length} to {last.Peers.Length}. Headers {string.Join(", ",last.Peers.Where(Marker).Select(p=>p.Name))}. Cells {string.Join(", ",sizes)}. No selection attempted.");
                throw new InvalidOperationException("No confirmed named list or model grid.");
            }
            if(checking && popup.Grid!=null && popup.Grid.Canvas.Width>popup.Grid.Viewport.Width+3)
                Trace(popup.Grid.Scroll==null?"No scroll control exposed. Some cells cannot be reached.":"Horizontal scroll control present. Scrolling remains untested.");
            var result=body(popup);acted=select;
            return result;
        } finally {CloseType(before,source,popup,acted);}
    }
    public void CheckPicker()
    {
        checking=true;
        var s=Initial();
        s.CheckScratch(s,false);
        Check(s.Family=="AMP" && s.ModelButton!=null && s.Model!="","Select the single AMP block in FX Edit.");
        Trace($"Edit {s.EditVersion}, AMP {s.Model}, {s.Channel}, {s.Scene}. No MIDI ports opened.");
        foreach(var (page,label) in new[]{("GEQ","Off / On"),("Extras","Out Boost")}){
            if(!s.Pages.ContainsKey(page))continue;
            var panel=Page(s,page);
            try{
                var k=panel.Items.SingleOrDefault(x=>x.Enabled && x.Name==label && x.Kind=="toggle");
                if(k==null){Trace(label+" unavailable.");continue;}
                if(Toggle(k.Node)!=null || Invoke(k.Node)!=null)Trace(label+" supports an automation action.");
                else {Hit(k.Node,label);Trace(label+" exact target confirmed without clicking.");}
            }catch(InvalidOperationException ex){Trace(ex.Message);}
            finally{Page(panel,s.Page);}
        }
        var plan=Types(s);
        Check(plan.Count>1,"No alternate TYPE entries confirmed.");
        Locked(s);
        Trace($"PASS TYPE opened and closed. {plan.Count} entries or grid positions. No model selected or MIDI sent.");
    }
    public TypePlan Types(View original)
    {
        var s=Locked(original);
        if(s.Model=="" || s.ModelButton==null)return new([],null);
        var plan=WithType(s,p=>new TypePlan(p.Rows.Select(r=>r.Name).Distinct().ToArray(),p.Grid),false);
        Locked(s);
        if(plan.IsGrid)Trace($"{s.Family} TYPE grid {plan.Grid.Columns} x {plan.Grid.Rows}. Each choice requires a live model read.");
        else Trace($"{s.Family} TYPE list, {plan.Names.Length} visible entries.");
        return plan;
    }
    View Settled(View previous,string expected=null)
    {
        string last=null;
        for(int i=0;i<12;i++){
            Thread.Sleep(145);
            var current=Read(true);
            if(current.Target!=previous.Target || current.Model=="" || current.Page=="" || current.ModelButton==null){
                last=null;continue;
            }
            if(expected!=null && current.Model!=expected){last=null;continue;}
            if(current.Context==last && (current.Model!=previous.Model || i>=4)){
                current.CheckScratch(start,false);Recheck(current);
                return current;
            }
            last=current.Context;
        }
        throw new InvalidOperationException("TYPE did not settle on the expected slot, channel and model.");
    }
    public View GridModel(View previous,GridShape board,Cell cell,string expected=null)
    {
        var source=Locked(previous);
        WithType(source,p=>{
            var now=p.State;
            var grid=p.Grid;
            Check(board.SameLayout(grid),"TYPE grid changed, rescan required.");
            if(!grid.Visible.ContainsKey(cell)){
                Check(grid.Scroll!=null,"TYPE column is off screen without a scrollbar.");
                var range=Range(now.Get(grid.Scroll));
                Check(now.Get(grid.Scroll).Current.IsEnabled && !now.Get(grid.Scroll).Current.IsOffscreen &&
                    range!=null && !range.Current.IsReadOnly,"TYPE scrollbar is read only or hidden.");
                double lo=range.Current.Minimum, hi=range.Current.Maximum;
                Check(double.IsFinite(lo) && double.IsFinite(hi) && hi>lo,"Invalid scroll range.");
                range.SetValue(lo+(hi-lo)*grid.Fraction(cell.Column));
                for(int i=0;i<6;i++){
                    Thread.Sleep(115);now=Inspect(true);
                    grid=GridShape.Match(now.Peers,source.Family);
                    if(board.SameLayout(grid) && grid.Visible.ContainsKey(cell))break;
                }
            }
            Check(board.SameLayout(grid) && grid.Visible.ContainsKey(cell),"Cannot verify scrolled TYPE cell.");
            var item=grid.Visible[cell];
            var node=now.Get(item);
            Check(node.Current.Name=="" && node.Current.BoundingRectangle==Bounds(node) && node.Current.IsEnabled && !node.Current.IsOffscreen,
                "TYPE cell moved.");
            Recheck(source);CancelPoint();
            if(Selectable(node)!=null || Invoke(node)!=null)Select(node);
            else LocalClick(source,node,false);
            return true;
        },true);
        var actual=Settled(source,expected);
        if(actual.Model!=source.Model)visited[(actual.Family,actual.Model)]=(board,cell);
        Trace($"{actual.Family} cell {cell.Column+1}/{cell.Row+1} read {actual.Model}.");
        return actual;
    }
    public View Model(View family,string name)
    {
        var s=Read();
        Check(s.Target==family.Target,"Cannot change TYPE after target change.");
        if(s.Model==name)return s;
        Check(name!="" && s.Model!="","TYPE unavailable.");
        if(visited.TryGetValue((s.Family,name),out var at))return GridModel(s,at.Board,at.Cell,name);
        WithType(s,p=>{
            Check(p.Grid==null,"Original grid location was not positively identified. Reload without saving.");
            var choices=p.Rows.Where(q=>q.Name==name).ToArray();
            Check(choices.Length==1,"No unique choice for "+name);
            Recheck(s);Choose(p.State,choices[0]);return true;
        },true);
        return Settled(s,name);
    }
}
