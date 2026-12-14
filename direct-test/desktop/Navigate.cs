using System.Text.RegularExpressions;
using U = System.Windows.Automation;
using E = System.Windows.Automation.AutomationElement;
using T = System.Windows.Automation.ControlType;
using static Guard;

partial class Editor
{
    // No keystrokes, global input or cursor movement. The MIDI session checks
    // the HWND, process, bounds and allowed message again before posting.
    void Target(E node, string op, int direction=0)
    {
        var c=node.Current;
        var r=c.BoundingRectangle;
        Check(c.ProcessId==start.Pid && c.IsEnabled && !c.IsOffscreen && !r.IsEmpty,"Target unavailable.");
        int x=checked((int)Math.Round(r.Left+r.Width/2)), y=checked((int)Math.Round(r.Top+r.Height/2));
        var hit=E.FromPoint(new System.Windows.Point(x,y));
        for(int depth=0;hit!=null && depth<12;depth++){
            if(Id(hit)==Id(node)){
                rpc(new{op,pid=start.Pid,x,y,direction});
                return;
            }
            hit=U.TreeWalker.RawViewWalker.GetParent(hit);
        }
        throw new InvalidOperationException("Keep Edit unobstructed.");
    }
    void Select(E e)
    {
        Check(e.Current.ProcessId==start.Pid && e.Current.IsEnabled,"Inactive or unrelated selection.");
        if(e.Current.IsOffscreen){
            var scroll=Pattern<U.ScrollItemPattern>(e,U.ScrollItemPattern.Pattern);
            Check(scroll!=null,"Cannot scroll to selection.");
            scroll.ScrollIntoView();
            Thread.Sleep(90);
        }
        Check(e.Current.ProcessId==start.Pid && e.Current.IsEnabled && !e.Current.IsOffscreen,"Selection unavailable.");
        if(Selectable(e) is {} pick)pick.Select();
        else if(Invoke(e) is {} invoke)invoke.Invoke();
        else throw new InvalidOperationException("No selection pattern.");
    }
    record Row(string Name, E Node, T Type);
    IEnumerable<Row> Popups()
    {
        var condition=new U.PropertyCondition(E.ProcessIdProperty,start.Pid);
        foreach(E win in E.RootElement.FindAll(U.TreeScope.Children,condition)){
            foreach(var node in Descendants(win)){
                var c=node.Current;var t=c.ControlType;
                if(c.ProcessId==start.Pid && !string.IsNullOrWhiteSpace(c.Name) && c.IsEnabled &&
                  (t==T.ListItem || t==T.MenuItem || t==T.RadioButton || t==T.DataItem || t==T.Button))
                    yield return new(c.Name,node,t);
            }
        }
    }
    Row[] Menu(E node, string current=null)
    {
        var known=Popups().Select(r=>Id(r.Node)).ToHashSet();
        Check(node!=null && node.Current.ProcessId==start.Pid && node.Current.IsEnabled,"No live selector.");
        if(current==null)Target(node,"menu");
        else if(Pattern<U.ExpandCollapsePattern>(node,U.ExpandCollapsePattern.Pattern) is {} box)box.Expand();
        else if(Invoke(node) is {} invoke)invoke.Invoke();
        else throw new InvalidOperationException("No TYPE picker pattern.");
        Thread.Sleep(380);
        var options=Popups().Where(r=>!known.Contains(Id(r.Node))).ToArray();
        string Parent(Row r)=>Id(U.TreeWalker.ControlViewWalker.GetParent(r.Node));
        if(current==null) {
            var sets=options.Where(r=>Families.ContainsValue(r.Name)).GroupBy(r=>(Parent(r),r.Type))
                .Where(g=>g.Select(r=>r.Name).Distinct().Count()>=2).ToArray();
            Check(sets.Length==1,"Unrecognized block menu.");
            return sets[0].ToArray();
        }
        var matches=options.Where(x=>x.Name==current).ToArray();
        Check(matches.Length==1,"Current TYPE missing or ambiguous in picker.");
        string group=Parent(matches[0]);
        return options.Where(x=>x.Type==matches[0].Type && Parent(x)==group).ToArray();
    }
    void Choose(Row[] rows, string name)
    {
        var hits=rows.Where(x=>x.Name==name).ToArray();
        Check(hits.Length==1 && hits[0].Node.Current.Name==name,"Missing or ambiguous selection "+name);
        Select(hits[0].Node);Thread.Sleep(480);
    }
    public View Family(string key)
    {
        var s=Read(true);
        if(s.Family=="") {
            Select(s.Tiles[s.Slot]);Thread.Sleep(280);
            s=Read(true);
            var picker=new List<Row>();
            foreach(var e in Descendants(s.Root)){
                var c=e.Current;
                if(c.ControlType!=T.RadioButton || c.IsOffscreen || !c.IsEnabled || c.BoundingRectangle.Top<s.Anchor.Bottom)continue;
                var match=Regex.Match(c.Name,@"^Grid row [0-9]+ column [0-9]+: *(.+)$");
                if(!match.Success)continue;
                string name=Block(match.Groups[1].Value);
                if(Families.ContainsKey(name))picker.Add(new(name,e,c.ControlType));
            }
            var options=picker.Where(r=>r.Name==key).ToArray();
            if(picker.Count>=2 && options.Length==1){
                Select(options[0].Node);Thread.Sleep(500);
                s=Read(true);
                Check(s.Family==key,"Cannot confirm inserted block.");
            }
        }
        if(s.Family!=key) {
            var menu=Menu(s.Tiles[s.Slot]);
            if(!menu.Any(r=>r.Name==Families[key]) && s.Family!=""){
                Choose(menu,Families[s.Family]);
                throw new InvalidOperationException("Family unavailable in Edit.");
            }
            Choose(menu,Families[key]);
            s=Read(true);
        }
        Check(s.Family==key,"Block replacement did not settle.");
        if(s.Selected!=s.Slot){Select(s.Tiles[s.Slot]);Thread.Sleep(240);}
        var selected=Read();
        Check(selected.Family==key,"Selected block changed.");
        return selected;
    }
    public View Locked(View reference)
    {
        var s=Read();
        Check(s.Context==reference.Context,"Block, model, page or channel changed.");
        return s;
    }
    public View Page(View original,string name)
    {
        var s=Read();
        Check(s.Target==original.Target && s.Model==original.Model,"Cannot select a page after a target change.");
        if(s.Page!=name){
            Check(s.Pages.TryGetValue(name,out var button) && button.Current.Name==name && button.Current.IsEnabled &&
                button.Current.ProcessId==start.Pid && !button.Current.IsOffscreen,"Page unavailable "+name);
            Invoke(button).Invoke();Thread.Sleep(240);
            s=Read();
        }
        Check(s.Page==name && s.Target==original.Target && s.Model==original.Model,"Page did not settle.");
        return s;
    }
    public string[] Types(View original)
    {
        var s=Locked(original);
        if(s.Model=="" || s.ModelButton==null)return [];
        var rows=Menu(s.ModelButton,s.Model);
        Choose(rows,s.Model);
        Locked(original);
        return rows.Select(r=>r.Name).ToArray();
    }
    public View Model(View family,string name)
    {
        var s=Read();
        Check(s.Target==family.Target,"Cannot change TYPE after target change.");
        if(s.Model!=name) {
            Check(name!="" && s.Model!="" && s.ModelButton!=null,"TYPE unavailable.");
            Choose(Menu(s.ModelButton,s.Model),name);
            s=Read();
        }
        Check(s.Model==name && s.Target==family.Target,"TYPE did not settle.");
        return s;
    }
    static E[] Choices(Knob p) => p.Kind!="choice"?[]:Descendants(p.Node)
        .Where(q=>q.Current.ControlType==T.ListItem && q.Current.IsEnabled).ToArray();
    public static string[] Names(Knob p) => Choices(p).Select(q=>q.Current.Name).ToArray();

    public void Step(Knob p, int d, Knob restore=null)
    {
        Check(d==1 || d==-1,"Invalid direction.");
        var e=p.Node;
        Check(e!=null && Id(e)==p.Id && e.Current.ProcessId==start.Pid && !e.Current.IsOffscreen &&
            e.Current.IsEnabled,"Stale control.");
        if(restore!=null && p.Same(restore))return;
        if(p.Kind=="toggle" && Toggle(e) is {} toggle) {
            Check(toggle.Current.ToggleState!=U.ToggleState.Indeterminate,"Indeterminate switch.");
            toggle.Toggle();return;
        }
        if(Range(e) is {} range && !range.Current.IsReadOnly){
            var r=range.Current;
            double span=r.Maximum-r.Minimum;
            Check(span>0 && double.IsFinite(span) && r.Value==p.Raw,"Range changed.");
            double delta=r.SmallChange>0 && r.SmallChange<=span/10?r.SmallChange:span/1000;
            double goal=restore==null?Math.Clamp(r.Value+d*delta,r.Minimum,r.Maximum):restore.Raw.Value;
            Check(double.IsFinite(goal) && goal>=r.Minimum && goal<=r.Maximum,"Unsafe range.");
            range.SetValue(goal);return;
        }
        if(p.Kind=="number" && Value(e) is {} vp && !vp.Current.IsReadOnly){
            Check(vp.Current.Value==p.Value,"Numeric value changed.");
            string text=restore?.Value??(decimal.Parse(p.Value,Inv)+d*0.01m).ToString(Inv);
            vp.SetValue(text);return;
        }
        if(p.Kind=="choice"){
            var choices=Choices(p);
            if(choices.Length>0){
                var names=choices.Select(q=>q.Current.Name).ToArray();
                int i=Array.IndexOf(names,p.Value);
                Check(i>=0 && names.Distinct().Count()==names.Length,"Ambiguous choice.");
                int j=restore==null?Math.Clamp(i+d,0,names.Length-1):Array.IndexOf(names,restore.Value);
                Check(j>=0,"Cannot restore choice.");
                Select(choices[j]);return;
            }
        }
        Check(p.Kind is "choice" or "knob","No safe step exposed by Edit.");
        Target(e,"wheel",d);
    }
}
