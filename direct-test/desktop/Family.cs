using System.Text.RegularExpressions;
using static Guard;

partial class Editor
{
    static readonly string[] ScratchOnly={"Cut Block","Copy Block","Delete Block","Full Reset Current Channel"};
    internal static string MenuChoice(string[] names,string key,bool permitted)
    {
        Check(permitted && Families.ContainsKey(key),"Scratch replacement is not authorized.");
        string label=Families[key];
        if(names.Distinct().Count(Families.ContainsValue)>=2 && names.Count(n=>n==label)==1)return label;
        // A populated slot on Edit 1.01.01 can expose only the four edit
        // commands. Clearing the sole confirmed scratch block is permitted
        // only by the separate full-scan acknowledgement.
        if(names.Length==ScratchOnly.Length && names.Order().SequenceEqual(ScratchOnly.Order()))return "Delete Block";
        throw new InvalidOperationException("Unrecognized block menu. No command selected.");
    }
    void Replace(View s,string key)
    {
        Check(AllowReplacement && s.Family!="" && s.Family!=key && s.Selected==s.Slot,"Unexpected block replacement.");
        var before=Inspect();
        Check(!before.Peers.Any(Marker),"TYPE overlay still open.");
        Recheck(s);CancelPoint();
        bool found=false;
        PickerUncertain=true;
        for(int pass=0;pass<2 && !found;pass++){
            if(pass==0)Target(s.Tiles[s.Slot],"menu");
            else LocalClick(s,s.Tiles[s.Slot],true);
            for(int i=0;i<7;i++){
                Thread.Sleep(i==0?290:110);
                var now=Inspect();
                var rows=NewChoices(before,now);
                if(rows.Any(r=>r.Kind=="MenuItem"))found=true;
                var sets=rows.Where(r=>Families.ContainsValue(r.Name) || ScratchOnly.Contains(r.Name))
                    .GroupBy(r=>(Parent(now.Get(r)),r.Kind)).Where(g=>g.Count()>=2).ToArray();
                if(sets.Length!=1)continue;
                found=true;
                var set=sets[0];
                var group=rows.Where(r=>r.Kind==set.Key.Kind && Parent(now.Get(r))==set.Key.Item1).ToArray();
                string chosen=MenuChoice(group.Select(r=>r.Name).ToArray(),key,AllowReplacement);
                var target=group.Single(r=>r.Name==chosen);
                Recheck(s);CancelPoint();
                Trace($"Scratch slot {s.Slot+1}, {s.Family} to {key}. Confirmed menu command {chosen}.");
                Choose(now,target);
                for(int n=0;n<8;n++){
                    Thread.Sleep(120);
                    var live=Inspect();
                    if(!group.Any(q=>live.Nodes.ContainsKey(q.Id))){
                        PickerUncertain=false;
                        return;
                    }
                }
                throw new InvalidOperationException("Block menu did not close.");
            }
        }
        throw new InvalidOperationException("Edit did not expose a safe block menu. No further selections.");
    }
    static string TileName(Peer p)
    {
        var match=Regex.Match(p.Name,@"^Grid row [0-9]+ column [0-9]+:\s*(.+)$");
        string label=match.Success?match.Groups[1].Value.Trim():p.Name;
        if(!match.Success && !Families.ContainsKey(label) && !Families.ContainsValue(label))return "";
        string code=Block(label);
        return Families.ContainsKey(code)?code:"";
    }
    void Insert(View s,string key)
    {
        Check(AllowReplacement && s.Family=="","Cannot insert into occupied slot.");
        for(int pass=0;pass<2;pass++){
            Recheck(s);CancelPoint();
            if(pass==0)Select(s.Tiles[s.Slot]);
            else {
                var invoke=Invoke(s.Tiles[s.Slot]);
                Check(invoke!=null,"Empty slot does not expose its effect picker.");
                invoke.Invoke();
            }
            for(int i=0;i<6;i++){
                Thread.Sleep(i==0?240:115);
                var now=Inspect();
                var tiles=now.Peers.Where(p=>IsChoice(p) && p.Box.Top>=s.Anchor.Bottom && TileName(p)!="")
                    .GroupBy(p=>(Parent(now.Get(p)),p.Kind))
                    .Where(g=>g.Select(TileName).Distinct().Count()>=3).ToArray();
                if(tiles.Length!=1)continue;
                var hits=tiles[0].Where(p=>TileName(p)==key).ToArray();
                Check(hits.Length==1,"No unique "+key+" in the live empty-slot picker.");
                var fresh=Read(true);
                Check(fresh.Family=="" && Selectable(fresh.Tiles[fresh.Slot])?.Current.IsSelected==true,
                      "Empty slot no longer selected.");
                Recheck(fresh);CancelPoint();
                var el=now.Get(hits[0]);
                Check(el.Current.Name==hits[0].Name,"Block selection changed.");
                Trace($"Insert {key} in empty slot {fresh.Slot+1}, {tiles[0].Count()} visible effects.");
                Select(el);
                return;
            }
        }
        throw new InvalidOperationException("Empty-slot chooser not identifiable. No effect chosen.");
    }
    public View Family(string key)
    {
        var s=Read(true);
        if(s.Family!=key){
            Check(AllowReplacement,"Block changed outside a full scan.");
            if(s.Family!=""){
                s.CheckScratch(start,false);
                Replace(s,key);
                for(int i=0;i<10;i++){
                    Thread.Sleep(120);s=Read(true);
                    if(s.Family=="" || s.Family==key)break;
                }
            }
            if(s.Family==""){Insert(s,key);Thread.Sleep(470);}
            for(int i=0;i<8;i++){
                s=Read(true);if(s.Family==key)break;
                Thread.Sleep(120);
            }
        }
        Check(s.Family==key,"Block replacement did not settle.");
        if(s.Selected!=s.Slot){Select(s.Tiles[s.Slot]);Thread.Sleep(270);}
        var selected=Read();
        Check(selected.Family==key,"Selected block changed.");
        Recheck(selected);
        return selected;
    }
}
