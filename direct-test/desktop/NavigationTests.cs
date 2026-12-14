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
    static void NavigationTests(Recipe recipe)
    {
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
