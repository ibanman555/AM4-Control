using System.Text.RegularExpressions;
using U = System.Windows.Automation;
using E = System.Windows.Automation.AutomationElement;
using T = System.Windows.Automation.ControlType;
using static Guard;

partial class Editor
{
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
    static E[] Choices(Knob p) => p.Kind!="choice"?[]:Descendants(p.Node)
        .Where(q=>q.Current.ControlType==T.ListItem && q.Current.IsEnabled).ToArray();
    public static string[] Names(Knob p) => Choices(p).Select(q=>q.Current.Name).ToArray();

    public void SwitchWheel(View s,Knob p,int direction,bool restoring)
    {
        var k=Locked(s).Find(p);
        var e=k.Node;
        Check(s.Family=="AMP" && k.Kind=="toggle" && k.Side==0 && k.Same(p) &&
            (s.Page,k.Name) is (("GEQ","Off / On") or ("Extras","Out Boost")) &&
            (Evidence.Normalize(k.Value),direction) is (("on",-1) or ("off",1)) &&
            e.Current.ControlType==T.CheckBox && e.Current.Name==Name(e) && Id(e)==k.Id,
            "Unconfirmed switch or direction.");
        var (x,y)=Hit(e,k.Name);
        Recheck(s);
        if(!restoring)CancelPoint();
        Check(e.Current.Name==Name(e) && e.Current.BoundingRectangle==Bounds(e) &&
            e.Current.IsEnabled && !e.Current.IsOffscreen,"Switch moved.");
        Trace($"{k.Name} checked wheel {direction}, restoring {restoring}.");
        rpc(new{op="wheel",pid=start.Pid,x,y,direction});
    }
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
        if(p.Kind=="toggle" && e.Current.ControlType==T.CheckBox &&
            (p.Name is "Off / On" or "Out Boost") && Evidence.Normalize(p.Value) is "on" or "off"){
            var panel=Read();
            Check(panel.Family=="AMP" && (panel.Page,p.Name) is (("GEQ","Off / On") or ("Extras","Out Boost")) &&
                panel.Find(p).Same(p) && e.Current.Name==Name(e),"Switch identity changed.");
            if(Invoke(e) is {} action)action.Invoke();
            else LocalClick(panel,e,false,p.Name,restore!=null);
            return;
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
