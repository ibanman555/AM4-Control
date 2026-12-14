using System.Drawing;

// Live TYPE pickers have either named list items or an anonymous, clipped grid.
// Geometry addresses a peer for selection only. It never determines a model,
// a MIDI address or an order in the catalog.
record Peer(string Id,string Kind,string Name,RectangleF Box);
record Cell(int Column,int Row);
record GridShape(Peer Close,RectangleF Viewport,RectangleF Canvas,int Columns,int Rows,
                 Dictionary<Cell,Peer> Visible,Peer Scroll,bool Filtered)
{
    public Peer ListOwner {get;init;}
    public Dictionary<Cell,Peer> Items {get;init;}
    public int Count => Items?.Count??Rows*Columns;
    public IEnumerable<Cell> All => Items!=null ? Items.Keys.OrderBy(k=>k.Column).ThenBy(k=>k.Row) : Enumerable.Range(0,Columns)
        .SelectMany(i=>Enumerable.Range(0,Rows).Select(j=>new Cell(i,j)));
    public double Fraction(int col) => Math.Clamp(((col+.5)*Canvas.Width/Columns-Viewport.Width/2)/
        Math.Max(1,Canvas.Width-Viewport.Width),0,1);
    public bool SameLayout(GridShape a) => a!=null && Columns==a.Columns && Rows==a.Rows && Count==a.Count &&
        (Items==null ? a.Items==null : a.Items!=null && Items.All(kv=>a.Items.ContainsKey(kv.Key))) &&
        !Filtered && !a.Filtered && Math.Abs(Canvas.Width-a.Canvas.Width)<=3 && Math.Abs(Canvas.Height-a.Canvas.Height)<=3 &&
        Math.Abs(Viewport.Width-a.Viewport.Width)<=3 && Math.Abs(Viewport.Height-a.Viewport.Height)<=3;
    public static Peer CloseButton(IReadOnlyList<Peer> all)
    {
        var found=(from b in all where b.Kind=="Button" && b.Name=="Filter by Color" && b.Box.Height>0
                   from c in all where c.Kind=="Button" && (c.Name is "btnClose" or "Close") && c.Box.Left>b.Box.Right &&
                       Math.Abs(c.Box.Top-b.Box.Top)<b.Box.Height
                   select c).ToArray();
        return found.Length==1?found[0]:null;
    }

    // A named AMP picker is acceptable only when the live current name
    // appears once in a coherent group of actual catalog choices.
    public static Peer[] CatalogRows(IEnumerable<Peer> added,ISet<string> models,string current)
    {
        var choices=added.Where(p=>p.Kind is "Button" or "RadioButton" or "MenuItem" or "TreeItem" or "ListItem" or "DataItem")
            .Where(p=>models.Contains(p.Name)).ToArray();
        if(choices.Length<3 || choices.Count(p=>p.Name==current)!=1 ||
            choices.Select(p=>p.Kind).Distinct().Count()!=1 ||
            choices.Select(p=>p.Name).Distinct().Count()!=choices.Length)return [];
        return choices;
    }
    public static GridShape Match(IReadOnlyList<Peer> all,string family)
    {
        if(family is not ("AMP" or "DRV" or "REV"))return null;
        var close=CloseButton(all);
        if(close==null)return null;
        var head=all.Single(x=>x.Kind=="Button" && x.Name=="Filter by Color" && x.Box.Right<close.Box.Left &&
            Math.Abs(x.Box.Top-close.Box.Top)<x.Box.Height).Box;
        if(family=="AMP" && !all.Any(p=>p.Name=="Cab Lock" && p.Kind=="Button" &&
            Math.Abs(p.Box.Top-head.Top)<head.Height && p.Box.Right<head.Left))return null;
        var inputs=all.Where(e=>e.Kind=="Edit" && e.Box.Left>head.Right && e.Box.Right<close.Box.Left &&
            Math.Abs(e.Box.Top-head.Top)<head.Height*.6 && e.Box.Width>3*head.Height).ToArray();
        if(inputs.Length!=1)return null;
        var search=inputs[0].Box;
        float h=search.Height;
        if(h<6)return null;
        var blank=all.Where(p=>p.Kind=="Custom" && p.Name=="" && p.Box.Width>0 && p.Box.Height>0).ToArray();
        var windows=blank.Select(p=>p.Box).Where(r=>r.Left<head.Left && r.Right>=close.Box.Right-h &&
            r.Top>=search.Bottom && r.Top<=search.Bottom+1.5*h && r.Height>3*h && r.Width>10*h)
            .GroupBy(r=>r).OrderByDescending(g=>g.Count()).ThenByDescending(g=>g.Key.Height).ToArray();
        if(windows.Length==0)return null;
        var view=windows[0].Key;
        if(windows.Length>1 && windows[1].Count()==windows[0].Count() && windows[1].Key.Height==view.Height)return null;
        var boards=blank.Select(p=>p.Box).Distinct().Where(r=>r!=view && Math.Abs(r.Top-view.Top)<=3 &&
            r.Left<=view.Left+3 && r.Right>view.Left+h && r.Height>view.Height*.72 && r.Bottom<=view.Bottom+3 &&
            r.Width>=view.Width*.1).ToArray();
        if(boards.Length!=1)return null;
        var board=boards[0];
        var bars=all.Where(e=>e.Kind=="ScrollBar" && e.Box.Width>10*e.Box.Height &&
            Math.Abs(e.Box.Left-view.Left)<h && Math.Abs(e.Box.Right-view.Right)<h &&
            Math.Abs(e.Box.Bottom-view.Bottom)<h && e.Box.Top>=board.Bottom-3).ToArray();
        if(bars.Length>1)return null;
        var peers=blank.Where(e=>Math.Abs(e.Box.Width-Math.Round(board.Width/Math.Max(1,Math.Round(board.Width/e.Box.Width))))<=4 && e.Box.Width>=view.Width*.1 && e.Box.Width<=view.Width*.5 &&
            e.Box.Height>=h*.5 && e.Box.Height<=h*1.6 && e.Box.Top>=view.Top-2 &&
            e.Box.Bottom<=board.Bottom+3 && e.Box.Left>=board.Left-3 && e.Box.Right<=board.Right+3).ToArray();
        if(peers.Length<3)return null;
        int cols=(int)Math.Round(board.Width/peers.Average(e=>e.Box.Width));
        var ys=peers.Select(p=>p.Box.Top).Distinct().OrderBy(t=>t).ToArray();
        int rows=ys.Length;
        if(cols<1 || cols>64 || rows<3 || rows>96 || rows*cols>1024 || Math.Abs(ys[0]-board.Top)>3 ||
            Math.Abs(peers.Max(p=>p.Box.Bottom)-board.Bottom)>4)return null;
        double dx=board.Width/cols,dy=board.Height/rows;
        var cells=new Dictionary<Cell,Peer>();
        var seen=new HashSet<Cell>();
        foreach(var peer in peers){
            var r=peer.Box;
            int col=(int)Math.Round((r.Left-board.Left)/dx);
            int row=(int)Math.Round((r.Top-board.Top)/dy);
            var key=new Cell(col,row);
            if(col<0 || col>=cols || row<0 || row>=rows || Math.Abs(r.Width-dx)>4 || Math.Abs(r.Height-dy)>4 ||
                Math.Abs(r.Left-board.Left-col*dx)>3 || Math.Abs(r.Top-board.Top-row*dy)>3 || !seen.Add(key))return null;
            // Ignore clipped peers even if the accessibility provider marks them visible.
            if(view.Contains(r.Left+r.Width/2,r.Top+r.Height/2))cells.Add(key,peer);
        }
        if(cells.Count<3)return null;
        return new(close,view,board,cols,rows,cells,bars.SingleOrDefault(),!string.IsNullOrWhiteSpace(inputs[0].Name));
    }
}

// Edit 1.01.01 can expose the same picker as one List with individually
// addressable ListItems. The accessibility names need not be model names.
// Reconstruct only real cells. Never create a target in an unfilled column.
static class ListPicker
{
    public static int Expected(string family)=>family switch {"AMP"=>251,"DRV"=>78,"REV"=>79,_=>0};
    public static GridShape Match(IReadOnlyList<Peer> added,string family,out string reason)
    {
        reason="No compatible TYPE list.";
        int count=Expected(family);
        if(count==0)return null;
        var heads=added.Where(p=>p.Kind=="Button" && p.Name=="Filter by Color").ToArray();
        if(heads.Length!=1)return null;
        var header=heads[0].Box;
        var h=header.Height;
        if(h<6 || (family=="AMP" && !added.Any(p=>p.Kind=="Button" && p.Name=="Cab Lock" &&
            p.Box.Right<header.Left && Math.Abs(p.Box.Top-header.Top)<h)))return null;
        var lists=added.Where(p=>p.Kind=="List" && p.Box.Left<header.Left && p.Box.Right>header.Right &&
            p.Box.Top>=header.Bottom-1 && p.Box.Top<=header.Bottom+2*h && p.Box.Height>3*h && p.Box.Width>10*h).ToArray();
        reason=$"Found {lists.Length} matching lists.";
        if(lists.Length!=1)return null;
        var list=lists[0];var v=list.Box;
        var bars=added.Where(p=>p.Kind=="ScrollBar" && Math.Abs(p.Box.Left-v.Left)<=3 &&
            Math.Abs(p.Box.Right-v.Right)<=3 && Math.Abs(p.Box.Bottom-v.Bottom)<=3 && p.Box.Height<h).ToArray();
        if(bars.Length>1){reason="Ambiguous TYPE scroll area.";return null;}
        var bottom=bars.Length==1?bars[0].Box.Top:v.Bottom;
        var items=added.Where(p=>p.Kind=="ListItem" && p.Box.Top>=v.Top-3 && p.Box.Bottom<=bottom+3).ToArray();
        reason=$"{family} list has {items.Length} items. Expected {count}. Check TYPE filters.";
        if(items.Length!=count || items.Select(p=>p.Id).Distinct().Count()!=count)return null;
        reason="Inconsistent TYPE item bounds.";
        var first=items.Min(p=>p.Box.Left);
        var last=items.Max(p=>p.Box.Right);
        var w=items.Average(p=>p.Box.Width);
        var height=bottom-v.Top;
        if(w<h*2 || w>v.Width*.5 || height<=0)return null;
        int columns=(int)Math.Round((last-first)/w);
        if(columns<1 || columns>64 || first>v.Left+3 || last<Math.Min(v.Right-3,v.Left+w))return null;
        double dx=(last-first)/columns;
        // Use distinct row starts instead of average rounded cell heights.
        var rows=items.Where(p=>p.Box.Left<first+dx*.5).Count();
        if(rows<3 || rows>96 || count>rows*columns || count<=rows*(columns-1))return null;
        double dy=height/rows;
        if(dy<h*.5 || dy>h*1.65)return null;
        var all=new Dictionary<Cell,Peer>();
        var visible=new Dictionary<Cell,Peer>();
        var viewport=new RectangleF(v.Left,v.Top,v.Width,height);
        foreach(var item in items){
            var b=item.Box;
            int x=(int)Math.Round((b.Left-first)/dx),y=(int)Math.Round((b.Top-v.Top)/dy);
            var cell=new Cell(x,y);
            if(x<0 || x>=columns || y<0 || y>=rows || x*rows+y>=count ||
               Math.Abs(b.Left-first-x*dx)>3 || Math.Abs(b.Top-v.Top-y*dy)>3 ||
               Math.Abs(b.Width-dx)>3 || Math.Abs(b.Height-dy)>3 || !all.TryAdd(cell,item))return null;
            if(viewport.Contains(b.Left+b.Width/2,b.Top+b.Height/2))visible.Add(cell,item);
        }
        if(visible.Count<3)return null;
        reason="";
        return new GridShape(GridShape.CloseButton(added),viewport,new(first,v.Top,last-first,height),
            columns,rows,visible,bars.SingleOrDefault(),false){Items=all,ListOwner=list};
    }
}
