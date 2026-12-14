SelfTest.Run();
int n=0;
foreach(string line in File.ReadLines(args[0])){
    var a=line.Split('\t');
    int count=0;
    if(!Wire.Run(a[3],f=>{
        if(!Wire.Frame(f)||Wire.Word(f,6)!=int.Parse(a[0])||Wire.Word(f,8)!=int.Parse(a[1])||f[10]!=int.Parse(a[2]))
            throw new Exception("Wire target mismatch "+line);
        f[^2]^=1;
        if(Wire.Frame(f))throw new Exception("Accepted corrupt checksum");
        count++;
    })||count!=1)throw new Exception("Invalid command count "+line);
    n++;
}
if(n<10000)throw new Exception("Incomplete audit");
Console.WriteLine($"PASS {n} directional commands with target, action, count and checksum, no MIDI");
var f1=new Wire.Display(58,3,13,0,"Off");
var f2=new Wire.Display(58,3,13,1000,"On");
var rows=new Observation[]{new(1,f1),new(2,f2),new(3,f1)};
var matches=Evidence.Candidates(rows,0,1,2,"Off","On");
var recipe=new Recipe("AMP|Shiver Clean|Amp|Bypass|toggle|0","58/3","DIRECT 58 3 7 1","DIRECT 58 3 7 1",new[]{"Bypass#0"});
if(Evidence.Authorize(recipe,recipe.layout,matches,1,"Off")!=recipe.plus ||
   Evidence.Authorize(recipe,new[]{"Other#0"},matches,1,"Off")!=null||
   Evidence.Authorize(recipe,recipe.layout,new[]{"58/3","58/46"},1,"Off")!=null||
   Evidence.Authorize(recipe,recipe.layout,matches,-1,"Off")!=null||
   Evidence.Candidates(rows,1,2,3,"Off","On").Length!=0||
   Evidence.Confirm(rows,1,"58/3","On",7)||
   !Evidence.Confirm(new Observation[]{new(4,f2 with {action=7}),new(5,f2)},3,"58/3","On",7)||
   Evidence.Authorize(recipe with {plus="PRESET 1"},recipe.layout,matches,1,"Off")!=null)
    throw new Exception("Unsafe mapper evidence");
Console.WriteLine("PASS mapper reversible candidate, conflicts, stale data, wrong direction, layout, physical display and command guard");
