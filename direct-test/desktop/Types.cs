using U=System.Windows.Automation;
using static Guard;

record TypePlan(string[] Names,GridShape Grid)
{
    public bool IsGrid => Grid!=null;
    public int Count => IsGrid?Grid.Count:Names.Length;
}

partial class Editor
{
    record Popup(Surface State,GridShape Grid,Peer[] Rows,Surface Before=null);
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
    string listReason;
    int capturedItems;
    void CaptureBounds(Peer[] added)
    {
        // The older summary kept one sample per item size and lost row spacing.
        // Preserve actual bounds locally, with no names, IDs or text contents.
        var items=added.Where(x=>x.Kind=="ListItem").Take(1024).ToArray();
        if(items.Length<=capturedItems)return;
        capturedItems=items.Length;
        var groups=items.OrderBy(x=>x.Box.Left).ThenBy(x=>x.Box.Top).GroupBy(x=>x.Box.Left);
        Trace($"TYPE item rectangles ({items.Length}) grouped by left edge. Each triple is top,width,height.");
        foreach(var group in groups){
            var entries=group.Select(x=>FormattableString.Invariant($"{x.Box.Top},{x.Box.Width},{x.Box.Height}"));
            Trace(FormattableString.Invariant($"x={group.Key}  {string.Join("  ",entries)}"));
        }
    }
    static string[] ChildIds(U.AutomationElement container)
    {
        U.AutomationElement[] nodes;
        using(Request().Activate())nodes=Descendants(container);
        return nodes.Where(n=>n.Cached.ControlType==U.ControlType.ListItem).Select(Id).ToArray();
    }
    void CheckItem(Surface now,GridShape grid,Cell cell)
    {
        var peer=grid.Items[cell];var item=now.Get(peer);
        var list=now.Get(grid.ListOwner);
        Check(Id(item)==peer.Id && item.Current.ControlType==U.ControlType.ListItem &&
            now.Windows[peer.Id]==now.Windows[grid.ListOwner.Id] &&
            list.Current.ProcessId==start.Pid && list.Current.IsEnabled && !list.Current.IsOffscreen &&
            list.Current.BoundingRectangle==Bounds(list) && item.Current.ProcessId==start.Pid &&
            item.Current.IsEnabled && item.Current.BoundingRectangle==Bounds(item) &&
            item.Current.Name==Name(item),"TYPE list or item changed.");
    }
    GridShape ReadList(Surface before,Surface now,View source,bool verbose)
    {
        var added=now.Peers.Where(p=>!before.Nodes.ContainsKey(p.Id)).ToArray();
        if(verbose){CaptureBounds(added);Describe(before,now);}
        var grid=ListPicker.Match(added,source.Family,out listReason);
        if(grid==null)return null;
        if(verbose)Trace($"Reconstructed {grid.Count} actual TYPE items across {grid.Columns} columns with up to {grid.Rows} rows.");
        var head=added.Single(p=>p.Kind=="Button" && p.Name=="Filter by Color");
        var inputs=added.Where(p=>p.Kind=="Edit" && p.Box.Left>head.Box.Right &&
            p.Box.Width>3*head.Box.Height && Math.Abs(p.Box.Top-head.Box.Top)<head.Box.Height).ToArray();
        Check(inputs.Length==1,"Missing or ambiguous TYPE search field.");
        var search=now.Get(inputs[0]);
        // The accessible Name can be the field label. Read the actual
        // content when the provider exposes it, never clear or edit it.
        var query=Value(search)?.Current.Value ??
            Pattern<U.TextPattern>(search,U.TextPattern.Pattern)?.DocumentRange.GetText(100);
        if(verbose)Trace($"Search value {(query==null?"unavailable":string.IsNullOrWhiteSpace(query)?"blank":"nonempty")}. No filter was changed.");
        Check(string.IsNullOrWhiteSpace(query),"TYPE search contains text. Clear the filter first.");
        var list=now.Get(grid.ListOwner);
        Check(list.Current.IsEnabled && !list.Current.IsOffscreen && list.Current.ProcessId==start.Pid,
            "Inactive TYPE list.");
        var members=ChildIds(list);
        if(verbose)Trace($"List subtree exposed {members.Length} items. New peers in {added.Select(a=>now.Windows[a.Id]).Distinct().Count()} windows.");
        if(members.Length==0){
            var areas=added.Where(p=>p.Kind=="Custom" && p.Name=="" && p.Box==grid.ListOwner.Box).ToArray();
            if(areas.Length==1)members=ChildIds(now.Get(areas[0]));
            if(verbose)Trace($"Matching viewport peers {areas.Length}, subtree items {members.Length}.");
        }
        Check(ListPicker.Confirm(added,grid,inputs[0],now.Windows,members,out var method),method);
        if(verbose)Trace($"TYPE membership by {method}. Checking a second snapshot.");
        if(verbose){
            var current=grid.Visible.Values.First();var item=now.Get(current);
            var far=now.Get(grid.Items[grid.All.Last()]);
            var scroll=Pattern<U.ScrollPattern>(list,U.ScrollPattern.Pattern);
            Trace($"TYPE list confirmed {grid.Count} owned items, {grid.Visible.Count} centers visible. Search value {(query==null?"unavailable, full count checked":"empty")}.");
            Trace($"List item capabilities. Invoke {Invoke(item)!=null}, Select {Selectable(item)!=null}, ScrollItem {Pattern<U.ScrollItemPattern>(far,U.ScrollItemPattern.Pattern)!=null}, horizontal scroll {scroll?.Current.HorizontallyScrollable==true}, range {grid.Scroll!=null && Range(now.Get(grid.Scroll))?.Current.IsReadOnly==false}.");
            Trace($"Model button expansion {Pattern<U.ExpandCollapsePattern>(source.ModelButton,U.ExpandCollapsePattern.Pattern)?.Current.ExpandCollapseState}.");
        }
        return grid;
    }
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
        } else if((!acted || (popup?.Grid?.Items!=null && Picker(after))) && source.ModelButton!=null &&
            Pattern<U.ExpandCollapsePattern>(source.ModelButton,U.ExpandCollapsePattern.Pattern) is {} box &&
            box.Current.ExpandCollapseState==U.ExpandCollapseState.Expanded)box.Collapse();
        else if(!acted && (popup==null || checking))throw new InvalidOperationException("Could not prove that the TYPE selector closed. No block change attempted.");
        var owned=popup?.Rows.Select(x=>x.Id).ToHashSet()??new HashSet<string>();
        if(popup?.Grid?.ListOwner!=null)owned.Add(popup.Grid.ListOwner.Id);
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
            listReason=null;capturedItems=0;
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
                        var list=ReadList(before,now,source,checking);
                        if(list!=null){
                            Thread.Sleep(95);
                            var repeat=last=Inspect(true);
                            var second=ReadList(before,repeat,source,false);
                            Check(ListPicker.Stable(list,second) &&
                                now.Windows[list.ListOwner.Id]==repeat.Windows[second.ListOwner.Id],
                                "TYPE entries or window changed between snapshots.");
                            if(checking)Trace($"Stable TYPE window and {second.Count} identical item identities and positions.");
                            popup=new(repeat,second,[],before);break;
                        }
                        // Never treat a partial grid of accessible list items as
                        // an ordinary row menu, even when a name happens to match.
                        if(now.Peers.Any(p=>p.Kind=="List" && !before.Nodes.ContainsKey(p.Id)) &&
                           now.Peers.Any(p=>p.Kind=="ListItem" && !before.Nodes.ContainsKey(p.Id)))continue;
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
            if((checking || popup==null) && capturedItems==0)Describe(before,last);
            if(popup==null){
                if(listReason!=null)Trace(listReason);
                var sizes=last.Peers.Where(p=>p.Kind=="Custom" && p.Name=="" && !before.Nodes.ContainsKey(p.Id))
                    .GroupBy(p=>(p.Box.Width,p.Box.Height)).OrderByDescending(g=>g.Count()).Take(10)
                    .Select(g=>$"{g.Key.Width}x{g.Key.Height} ({g.Count()})");
                Trace($"{source.Family} TYPE unrecognized. {newCount} named choices. Peers {before.Peers.Length} to {last.Peers.Length}. Headers {string.Join(", ",last.Peers.Where(Marker).Select(p=>p.Name))}. Cells {string.Join(", ",sizes)}. No selection attempted.");
                throw new InvalidOperationException(listReason??"No confirmed named list or model grid.");
            }
            if(checking && popup.Grid!=null && popup.Grid.Items==null && popup.Grid.Canvas.Width>popup.Grid.Viewport.Width+3)
                Trace(popup.Grid.Scroll==null?"No scroll control exposed. Some cells cannot be reached.":"Horizontal scroll control present. Scrolling remains untested.");
            if(popup.Grid?.Items!=null && !select){
                var owner=popup.State.Get(popup.Grid.ListOwner);
                var selected=Pattern<U.SelectionPattern>(owner,U.SelectionPattern.Pattern)?.Current.GetSelection();
                if(selected?.Length==1){
                    var matching=popup.Grid.Items.Where(k=>k.Value.Id==Id(selected[0])).ToArray();
                    if(matching.Length==1){
                        Recheck(source);
                        visited[(source.Family,source.Model)]=(popup.Grid,matching[0].Key);
                        Trace("Original TYPE has one selected item. Restoration requires exact model readback.");
                    }
                }
                if(checking)CheckAccess(source,popup);
            }
            var result=body(popup);acted=select;
            return result;
        } finally {CloseType(before,source,popup,acted);}
    }
    void CheckAccess(View source,Popup popup)
    {
        var board=popup.Grid;
        var state=popup.State;
        var first=board.All.First(c=>board.Visible.ContainsKey(c));
        var peer=state.Get(board.Visible[first]);
        CheckItem(state,board,first);
        Check(!peer.Current.IsOffscreen,"First visible TYPE entry reported off screen.");
        Recheck(source);
        if(Invoke(peer)!=null || Selectable(peer)!=null)
            Trace("First visible TYPE entry exposes a selection action. No selection attempted.");
        else {
            var pt=Hit(peer,"first TYPE entry");
            Trace($"First visible TYPE entry hit confirmed at {pt.X},{pt.Y}. No click issued.");
        }
        var target=board.All.FirstOrDefault(c=>!board.Visible.ContainsKey(c));
        if(target==null){Trace("All list item centers are visible.");return;}
        var list=state.Get(board.ListOwner);
        var bar=board.Scroll==null?null:state.Get(board.Scroll);
        var scroll=Pattern<U.ScrollPattern>(list,U.ScrollPattern.Pattern);
        var range=bar==null?null:Range(bar);
        Action move,restore;
        if(scroll?.Current.HorizontallyScrollable==true && scroll.Current.HorizontalScrollPercent is >=0 and <=100){
            double pos=scroll.Current.HorizontalScrollPercent;
            move=()=>scroll.SetScrollPercent(100*board.Fraction(target.Column),U.ScrollPattern.NoScroll);
            restore=()=>scroll.SetScrollPercent(pos,U.ScrollPattern.NoScroll);
        }else if(range!=null && !range.Current.IsReadOnly && bar.Current.IsEnabled && !bar.Current.IsOffscreen){
            double pos=range.Current.Value;
            move=()=>ScrollRange(state,board,target);
            restore=()=>range.SetValue(pos);
        }else{
            Trace("No reversible scroll test available. Offscreen access remains untested.");
            return;
        }
        // Change only the scroll position. No item activation in check mode.
        bool reached=false;
        try{
            Recheck(source);
            move();
            for(int i=0;i<5;i++){
                Thread.Sleep(125);
                var now=Inspect(true);
                var next=ReadList(popup.Before,now,source,false);
                if(board.SameLayout(next) && next.Visible.ContainsKey(target)){
                    CheckItem(now,next,target);
                    reached=true;break;
                }
            }
        }finally{
            Recheck(source);
            if(list.Current.ProcessId!=source.Pid || list.Current.IsOffscreen)
                throw new InvalidOperationException("TYPE list changed during scroll check.");
            restore();
            Thread.Sleep(220);
        }
        var restored=ReadList(popup.Before,Inspect(true),source,false);
        Check(board.SameLayout(restored) && Math.Abs(board.Canvas.Left-restored.Canvas.Left)<=3,
            "Cannot confirm the starting scroll position.");
        Check(reached,"Scroll did not expose the requested TYPE item.");
        Trace("Scroll reached an offscreen item and returned to the starting position.");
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
                else {
                    var pt=Hit(k.Node,label);
                    Trace($"{label} exact target confirmed without clicking. Bounds {Bounds(k.Node).ToString(Inv)}, hit {pt.X},{pt.Y}.");
                }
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
        if(plan.Grid?.Items!=null)Trace($"{s.Family} TYPE list with {plan.Count} choices. Each actual model must be read back from Edit.");
        else if(plan.IsGrid)Trace($"{s.Family} TYPE grid {plan.Grid.Columns} x {plan.Grid.Rows}. Each choice requires a live model read.");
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
                if(grid.Items!=null){
                    var row=now.Get(grid.Items[cell]);
                    CheckItem(now,grid,cell);
                    var scroll=Pattern<U.ScrollPattern>(now.Get(grid.ListOwner),U.ScrollPattern.Pattern);
                    var itemScroll=Pattern<U.ScrollItemPattern>(row,U.ScrollItemPattern.Pattern);
                    if(scroll?.Current.HorizontallyScrollable==true)
                        scroll.SetScrollPercent(100*grid.Fraction(cell.Column),U.ScrollPattern.NoScroll);
                    else if(grid.Scroll!=null && Range(now.Get(grid.Scroll))?.Current.IsReadOnly==false)
                        ScrollRange(now,grid,cell);
                    else if(itemScroll!=null)itemScroll.ScrollIntoView();
                    else throw new InvalidOperationException("No verified way to scroll TYPE items.");
                }else ScrollRange(now,grid,cell);
                for(int i=0;i<8;i++){
                    Thread.Sleep(115);now=Inspect(true);
                    grid=board.Items==null?GridShape.Match(now.Peers,source.Family):ReadList(p.Before,now,source,false);
                    if(board.SameLayout(grid) && grid.Visible.ContainsKey(cell))break;
                }
            }
            Check(board.SameLayout(grid) && grid.Visible.ContainsKey(cell),"Cannot verify scrolled TYPE cell.");
            var item=grid.Visible[cell];
            var node=now.Get(item);
            Check(node.Current.ProcessId==start.Pid && node.Current.Name==Name(node) &&
                node.Current.BoundingRectangle==Bounds(node) && node.Current.IsEnabled && !node.Current.IsOffscreen,
                "TYPE cell moved.");
            if(grid.Items!=null)CheckItem(now,grid,cell);
            else Check(node.Current.Name=="","Unexpected named cell.");
            Recheck(source);CancelPoint();
            if(grid.Items!=null && Invoke(node) is {} invoke)invoke.Invoke();
            else if(Selectable(node)!=null || Invoke(node)!=null)Select(node);
            else LocalClick(source,node,false);
            return true;
        },true);
        var actual=Settled(source,expected);
        if(board.Items!=null && actual.Family=="AMP")
            Check(Models.Contains(actual.Model),"Unrecognized model after TYPE selection.");
        if(actual.Model!=source.Model)
            visited[(actual.Family,actual.Model)]=(board,cell);
        Trace($"{actual.Family} cell {cell.Column+1}/{cell.Row+1} read {actual.Model}.");
        return actual;
    }
    static void ScrollRange(Surface now,GridShape grid,Cell cell)
    {
        Check(grid.Scroll!=null,"TYPE column is off screen without a scrollbar.");
        var range=Range(now.Get(grid.Scroll));
        Check(now.Get(grid.Scroll).Current.IsEnabled && !now.Get(grid.Scroll).Current.IsOffscreen &&
            range!=null && !range.Current.IsReadOnly,"TYPE scrollbar is read only or hidden.");
        double lo=range.Current.Minimum, hi=range.Current.Maximum;
        Check(double.IsFinite(lo) && double.IsFinite(hi) && hi>lo,"Invalid scroll range.");
        range.SetValue(lo+(hi-lo)*grid.Fraction(cell.Column));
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
