using System.Text.Json.Nodes;
using static Guard;

static partial class Checks
{
    sealed partial class Fixture
    {
        public bool Closed,Stuck,CalledNext,CalledTypes;
        public string Reports;
        public bool AllowReplacement {get;set;}
        public bool PickerUncertain {get;private set;}
        public View Initial(){Set("Off");S.EditVersion="1.01.01";return S;}
        public View Read(bool loose=false)=>S;
        public View Family(string key)
        {
            if(key=="AMP")return S;
            CalledNext=true;
            Check(AllowReplacement && key=="CHO" && !PickerUncertain,"Unsafe handoff.");
            throw new InvalidOperationException("Keep Edit unobstructed.");
        }
        public View Page(View original,string name)=>S;
        public TypePlan Types(View original)
        {
            CalledTypes=true;
            Check(Sent==1 && S.Find(P).Value=="Off","Loaded type was skipped.");
            var before=JsonNode.Parse(File.ReadAllText(Path.Combine(Reports,"results.json"))).AsArray();
            Check(before.Count==9 && before.All(x=>x["name"]!=null),"Missing disk inventory.");
            PickerUncertain=Stuck;
            throw new InvalidOperationException("Current TYPE missing or ambiguous in picker.");
        }
        public View GridModel(View previous,GridShape board,Cell cell,string expected=null)=>throw new Exception("Unexpected grid switch.");
        public View Model(View family,string name){Check(name==S.Model,"Unexpected model change.");return S;}
    }
    // Reconstruction from aggregate picker-check dimensions. Item labels,
    // exact locations not present in the report, and IDs are synthetic.
    static void AccessiblePickerTests()
    {
        var added=new List<Peer>{
            new("panel","Custom","",new(1,29,1146,687)),
            new("cab","Button","Cab Lock",new(116,80,64,23)),
            new("multi","Button","Multi-select for colors",new(540,80,24,23)),
            new("filter","Button","Filter by Color",new(572,81,86,23)),
            new("pin1","Button","Pin window open",new(969,82,19,20)),
            new("pin2","Button","Pin window open",new(998,82,19,20)),
            new("search","Edit","Search",new(694,83,217,22)),
            new("clear","Button","Clear search",new(913,87,13,13)),
            new("owner","List","Types",new(114,113,919,518)),
            new("area","Custom","",new(114,113,919,518)),
            new("scroll","ScrollBar","",new(114,621,919,10))};
        for(int n=0;n<251;n++){
            int x=n/24,y=n%24;
            int w=x%2==0 && x<10?190:189;
            int h=y is 6 or 14 or 21?21:22;
            added.Add(new($"peer{n}","ListItem",$"Item {n}",new(114+(int)(189.5*x),113+(int)(y*508.0/24)-(y==6?1:0),w,h)));
        }
        var grid=ListPicker.Match(added,"AMP",out var why);
        Check(added.Count==262 && grid!=null && grid.Count==251 && grid.Rows==24 && grid.Columns==11 &&
              grid.All.Count()==251 && grid.All.Last()==new Cell(10,10) && grid.Visible.Count==120 &&
              !grid.Visible.ContainsKey(new Cell(10,10)) && grid.Close==null,"TYPE list recognition. "+why);
        var window=added.ToDictionary(p=>p.Id,p=>"Edit");
        var ids=grid.Items.Values.Select(p=>p.Id).ToArray();
        bool Confirm(IEnumerable<Peer> peers,params string[] children)
            =>ListPicker.Confirm(peers.ToArray(),grid,added[6],window,children,out _);
        Check(Confirm(added,ids) && Confirm(added) &&
            !Confirm(added,ids[..^1]) && !Confirm(added,ids[..^1].Append("foreign").ToArray()) &&
            !Confirm(added.Where(p=>p.Id!="area")) &&
            !Confirm(added.Where(p=>p.Id!="peer1")) &&
            !Confirm(added.Append(added[9])),"Wrong scope for TYPE items.");
        window["peer42"]="Other";
        Check(!Confirm(added) && !Confirm(added,ids),"Mixed TYPE windows.");
        window["peer42"]="Edit";
        var repeated=ListPicker.Match(added.AsEnumerable().Reverse().ToArray(),"AMP",out _);
        var replaced=ListPicker.Match(added.Select(p=>p.Id=="peer2"?p with{Id="new"}:p).ToArray(),"AMP",out _);
        Check(ListPicker.Stable(grid,repeated) && !ListPicker.Stable(grid,replaced) &&
            !ListPicker.Stable(grid,null),"TYPE snapshot mismatch.");
        var shifted=added.Select(p=>p.Kind=="ListItem"?p with{Box=new(p.Box.Left-1166,p.Box.Top,p.Box.Width,p.Box.Height)}:p).Reverse().ToArray();
        var scrolled=ListPicker.Match(shifted,"AMP",out _);
        Check(grid.SameLayout(scrolled) && scrolled.Visible[new(10,10)].Id=="peer250" &&
              !scrolled.Visible.ContainsKey(new(0,0)),"Scroll changed items.");
        // An alternate arrangement has exactly the same size histogram and
        // sample positions as the original report. A 21 px row pitch over
        // a 508 px viewport used to miss the last row by more than 3 px.
        int entry=0;
        var compact=added.Select(p=>{
            if(p.Kind!="ListItem")return p;
            var r=p.Box;
            r.Y=113+21*(entry++%24);
            return p with{Box=r};
        }).ToArray();
        var packed=ListPicker.Match(compact,"AMP",out why);
        Check(packed?.Count==251 && packed.Items[new(0,23)].Id=="peer23" &&
            packed.All.Last()==new Cell(10,10),"Padded list rejected. "+why);
        var sparse=compact.ToArray();
        var last=sparse[^1];
        sparse[^1]=last with{Box=new(last.Box.Left,last.Box.Top+42,last.Box.Width,last.Box.Height)};
        var spaced=ListPicker.Match(sparse,"AMP",out why);
        Check(spaced?.Count==251 && !packed.SameLayout(spaced),"Unexpected item drift was missed.");
        var duplicate=added.ToArray();
        duplicate[^1]=duplicate[^1] with{Box=duplicate[^2].Box};
        Check(ListPicker.Match(added.SkipLast(1).ToArray(),"AMP",out _)==null &&
            ListPicker.Match(added.Where(p=>p.Id!="cab").ToArray(),"AMP",out _)==null &&
            ListPicker.Match(added.Append(added[8] with{Id="other"}).ToArray(),"AMP",out _)==null &&
            ListPicker.Match(duplicate,"AMP",out _)==null &&
            ListPicker.Match(added,"DRV",out _)==null,"Ambiguous list accepted.");
    }
    static void NavigationTests(Recipe recipe)
    {
        AccessiblePickerTests();
        var retry=JsonNode.Parse("""
        {"attempt":2,"conditional":"","identifier":"a","value":"Off","firstAttempt":{
            "identifier":"a","value":"Off","reason":"No movement exposed by Edit.",
            "beforeMidi":{"sample":{"latest":{}}},"changedMidi":{"sample":{"matches":0}}}}
        """).AsObject();
        bool CanTry()=>Probe.SwitchRetry(retry,"GEQ|Off / On","58/133",true);
        Check(CanTry() && Probe.SwitchRetry(retry,"Extras|Out Boost","58/150",true) &&
            !Probe.SwitchRetry(retry,"GEQ|Off / On","58/150",true) &&
            !Probe.SwitchRetry(retry,"GEQ|Off / On","58/133",false),"Switch retry scope.");
        retry["identifier"]="other";Check(!CanTry(),"Replaced switch.");
        retry["identifier"]="a";retry["firstAttempt"]["changedMidi"]["sample"]["matches"]=1;
        Check(!CanTry(),"Repeated input despite MIDI movement.");
        foreach(var name in Editor.Families.Keys){
            var plan=Scan.Order(name,"Full");
            Check(plan.Length==19 && plan[0]==name && plan.Distinct().Count()==19 && Scan.Order(name,"Type").SequenceEqual(new[]{name}),
                "Loaded block first.");
        }
        string[] limited=["Cut Block","Copy Block","Delete Block","Full Reset Current Channel"];
        Check(Editor.MenuChoice(limited,"CHO",true)=="Delete Block" &&
              Editor.MenuChoice(["Amp","Chorus","Delay"],"CHO",true)=="Chorus","Known effect menus.");
        Reject(()=>Editor.MenuChoice(limited,"CHO",false));
        Reject(()=>Editor.MenuChoice(["Delete Block","Full Reset Current Channel"],"CHO",true));
        Reject(()=>Editor.MenuChoice(["Amp","Chorus","Chorus"],"CHO",true));
        // Representative anonymous picker with one clipped column. Identities
        // are synthetic. Neither positions nor row order specify a model.
        var peers=new List<Peer>{
            new("filter","Button","Filter by Color",new(530,100,115,31)),
            new("cab","Button","Cab Lock",new(130,100,85,31)),
            new("close","Button","btnClose",new(1070,100,28,26)),
            new("search","Edit","",new(710,103,256,30)),
            new("outer","Custom","",new(110,146,1000,620)),
            new("inner","Custom","",new(110,146,1000,620)),
            new("canvas","Custom","",new(110,146,1440,600)),
            new("scroll","ScrollBar","",new(110,750,1000,12))};
        for(int col=0;col<6;col++)for(int row=0;row<20;row++)
            peers.Add(new($"{col}-{row}","Custom","",new(110+col*240,146+row*30,240,30)));
        var grid=GridShape.Match(peers,"AMP");
        Check(grid!=null && grid.Rows==20 && grid.Columns==6 && grid.Visible.Count==80 &&
              !grid.Visible.ContainsKey(new Cell(4,0)) && grid.Fraction(5)==1 && grid.Fraction(0)==0,"Grid clipping.");
        Check(GridShape.Match(peers,"CHO")==null && GridShape.Match(peers.Skip(1).ToArray(),"AMP")==null &&
              GridShape.Match(peers.Append(peers[^1] with{Id="duplicate"}).ToArray(),"AMP")==null,"Unsafe TYPE geometry accepted.");
        var localized=peers.Select(p=>p.Id=="close"?p with{Name="Close"}:p).ToArray();
        Check(grid.SameLayout(GridShape.Match(localized,"AMP")) &&
              GridShape.Match(peers.Append(localized[2]).ToArray(),"AMP")==null,"Close button ambiguity.");
        var names=new HashSet<string>{"Current","Other","Third"};
        var items=names.Select(name=>new Peer(name,"ListItem",name,new(5,5,15,10))).ToArray();
        Check(GridShape.CatalogRows(items,names,"Current").Length==3 &&
              GridShape.CatalogRows(items,names,"Missing").Length==0 &&
              GridShape.CatalogRows(items.Append(items[1]),names,"Current").Length==0 &&
              GridShape.CatalogRows(items.Skip(1),names,"Current").Length==0,"Catalog picker row identity.");
        peers[3]=peers[3] with{Name="searching"};
        Check(!grid.SameLayout(GridShape.Match(peers,"AMP")),"Filtered results accepted as full list.");
        foreach(var (mode,stuck) in new[]{("Full",true),("Full",false),("Block",false),("Type",false)}){
            var tmp=Directory.CreateTempSubdirectory("AM4-flow-").FullName;
            try {
                var sim=new Fixture(recipe){Stuck=stuck,Reports=tmp};
                var scan=new Scan(tmp,"3.00",mode,false,sim.Simulate,_=>{},null,sim,_=>{});
                if(mode=="Full")Reject(scan.Run);else scan.Run();
                var exported=JsonNode.Parse(File.ReadAllText(Path.Combine(tmp,"results.json"))).AsArray();
                var verified=JsonNode.Parse(File.ReadAllText(Path.Combine(tmp,"verified.json")))["mappings"].AsArray();
                Check(sim.Closed && sim.Sent==1 && sim.Steps==2 && sim.CalledTypes==(mode!="Type") &&
                    sim.CalledNext==(mode=="Full" && !stuck) && verified.Count==1 &&
                    exported.Count(x=>x["block"]?.ToString()=="AMP")==9,"Navigation replay failed.");
                if(mode!="Type")Check(exported.Any(r=>(string)r["reason"] is string s && s.Contains("Current TYPE missing")),
                    "Missing picker diagnostic.");
                if(sim.CalledNext)Check(exported.Any(r=>(string)r["reason"]=="Keep Edit unobstructed."),"Missing obstruction diagnostic.");
            } finally {Directory.Delete(tmp,true);}
        }
    }
}
