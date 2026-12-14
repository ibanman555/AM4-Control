using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Guard;

record Scope(string firmware, string editVersion, int preset, string scene, int slot, string block, string channel, string model, string page);
record RunInfo(Scope scope, string mode, string id);
sealed class Results(string dir, Scope scope)
{
    static readonly JsonSerializerOptions Readable=new(){WriteIndented=true};
    readonly Dictionary<string,JsonObject> rows=new();
    string folder;
    public string Mode {get;private set;}
    public int Verified {get;private set;}
    public int Failed {get;private set;}
    public int Other => rows.Count-Verified-Failed;
    public int Pending {get;private set;}
    public int Inactive {get;private set;}
    public int Unresolved => Other-Pending-Inactive;
    public string Counts => $"Verified {Verified}     Failed {Failed}     Unresolved {Unresolved}     Inactive {Inactive}     Pending {Pending}";
    static string Digest(string text) => Sha(Encoding.UTF8.GetBytes(text));
    static void Write(string file,string text)
    {
        string tmp=file+".new";
        File.WriteAllText(tmp,text,new UTF8Encoding(false));
        File.Move(tmp,file,true);
    }
    void Count(JsonObject r,int sign)
    {
        if((string)r["status"]=="verified") Verified+=sign;
        if((string)r["status"]=="failed") Failed+=sign;
        if((string)r["status"]=="pending") Pending+=sign;
        if((string)r["status"]=="disabled") Inactive+=sign;
    }
    static bool ValidSwitch(JsonObject r,string address)
    {
        var proof=r["probe"];
        if((string)proof?["method"]!="catalog-switch" || (string)r["editStep"]!="catalog-switch" ||
           (string)r["block"]!="AMP" || (string)r["kind"]!="toggle" || (int?)r["side"]!=0 ||
           string.IsNullOrWhiteSpace((string)r["model"]) || (string)r["restoredEdit"]!=(string)r["value"])return false;
        var pair=address switch{"58/133"=>"GEQ|Off / On","58/150"=>"Extras|Out Boost",_=>null};
        if(pair==null || pair!=r["page"]+"|"+r["name"] ||
            (string)proof["key"]!=$"AMP|{r["model"]}|{pair}|toggle|0")return false;
        string a=Evidence.Normalize((string)r["value"]);
        if(a is not ("on" or "off"))return false;
        bool on=a=="off";
        string prefix="DIRECT "+address.Replace('/',' ')+" 2 ";
        if((string)proof["cmd"]!=prefix+(on?"1":"0") || (string)r["reverse"]?["cmd"]!=prefix+(on?"0":"1") ||
            Evidence.Normalize((string)r["directValue"])!=(on?"on":"off"))return false;
        var baseline=proof["baseline"]?.Deserialize<Sample>();
        var samples=r["response"]?["samples"]?.Deserialize<Sample[]>();
        var back=r["restored"]?["samples"]?.Deserialize<Sample[]>();
        return baseline?.Address==address && baseline.Display && baseline.Shows(a) &&
            baseline.index>(long?)proof["begin"] && baseline.index<=(long?)proof["test"] &&
            samples!=null && back!=null && samples.All(x=>x.Address==address && x.index>(long?)proof["test"]) &&
            back.All(x=>x.Address==address && x.index>(long?)r["reverse"]["restoration"]) &&
            ProbeTraffic.Reply(samples,2,out var changed) && changed.Shows((string)r["directValue"]) &&
            changed.Different(baseline) && ProbeTraffic.Reply(back,2,out var original) && original.Same(baseline);
    }
    public static bool Valid(JsonObject r)
    {
        try {
            if(r["restoredEdit"]==null || (string)r["restoredEdit"]!=(string)r["value"] ||
                (int?)r["restoreSnapshots"]!=2)return false;
            string address=(string)r["address"];
            if(r["extension"]!=null && ((bool?)r["firstFine"]?["rounded"]!=true ||
                (bool?)r["reverse"]?["middle"]!=true || (bool?)r["midRestore"]?["verified"]!=true ||
                (string)r["finalReverse"]?["cmd"]!=(string)r["reverse"]?["cmd"]))return false;
            return (string)r["status"]=="verified" && string.IsNullOrEmpty((string)r["conditional"]) &&
                !string.IsNullOrEmpty(address) && address==(string)r["expected"] &&
                (r["editStep"]!=null || r["probe"]?["method"]!=null ? ValidSwitch(r,address) :
                    r["probe"]?["candidates"] is JsonArray a && a.Count==1 && (string)a[0]==address) &&
                !string.IsNullOrEmpty((string)r["probe"]["cmd"]) &&
                !string.IsNullOrEmpty((string)r["reverse"]?["cmd"]) && (bool?)r["reverse"]?["unchanged"]==false &&
                (bool?)r["restored"]?["verified"]==true && (bool?)r["response"]?["verified"]==true &&
                !string.IsNullOrEmpty((string)r["directValue"]) && (string)r["value"]!=(string)r["directValue"];
        } catch(Exception e) when(e is InvalidOperationException or JsonException or NullReferenceException or FormatException){return false;}
    }
    public void Begin(string mode)
    {
        string bucket=Path.Combine(dir,"scans-0210",Digest(JsonSerializer.Serialize(scope)));
        Directory.CreateDirectory(bucket);
        string current=Path.Combine(bucket,"current.json");
        bool resume=mode is "Resume" or "Retry";
        RunInfo info;
        if(resume) {
            Check(File.Exists(current),"No scan matches this firmware, Edit version, preset, scene, slot, channel, model and page.");
            info=JsonSerializer.Deserialize<RunInfo>(File.ReadAllText(current));
            Check(info.scope==scope && Regex.IsMatch(info.id,"^[a-f0-9]{32}$"),"Invalid checkpoint.");
        } else info=new(scope,mode,Guid.NewGuid().ToString("N"));
        Check(info.mode is "Switches" or "Type" or "Block" or "Validate" or "Full","Invalid scan scope.");
        Mode=info.mode;
        folder=Path.Combine(bucket,info.id);
        if(!resume) {
            Directory.CreateDirectory(folder);
            Write(current,JsonSerializer.Serialize(info));
            return;
        }
        foreach(string f in Directory.EnumerateFiles(folder,"*.json")){
            var record=JsonNode.Parse(File.ReadAllText(f));
            var row=record["row"].AsObject();
            string key=(string)row["key"];
            Check(Digest(key)==Path.GetFileNameWithoutExtension(f) && Digest(row.ToJsonString())==(string)record["hash"] &&
                (string)row["firmware"]==scope.firmware && (string)row["editVersion"]==scope.editVersion &&
                ((string)row["status"]!="verified" || Valid(row)), "Invalid checkpoint record.");
            rows.Add(key,row);
            Count(row,1);
        }
        Check(rows.Count!=0,"No completed probes to resume.");
    }
    public bool Skip(string key,string mode)
    {
        if(mode is not ("Resume" or "Retry"))return false;
        if(!rows.TryGetValue(key,out var old))return mode=="Retry";
        return (string)old["status"]=="verified" || (mode=="Resume" && (string)old["status"]=="disabled");
    }
    public void Record(JsonObject row)
    {
        row["firmware"]=scope.firmware;
        row["editVersion"]=scope.editVersion;
        row["utc"]=DateTime.UtcNow.ToString("O",Inv);
        string key=(string)row["key"];
        Check((string)row["status"]!="verified" || Valid(row),"Invalid evidence.");
        string text=row.ToJsonString();
        Write(Path.Combine(folder,Digest(key)+".json"),JsonSerializer.Serialize(new{hash=Digest(text),row}));
        if(rows.TryGetValue(key,out var old))Count(old,-1);
        rows[key]=row.DeepClone().AsObject();Count(row,1);
    }
    static string Cell(string s)
    {
        s??="";
        if(Regex.IsMatch(s,@"^\s*[=+@-]") && !decimal.TryParse(s,System.Globalization.NumberStyles.Float,Inv,out _))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    readonly Queue<string> notes=new();
    public void Note(string message)
    {
        if(notes.Count>=150)notes.Dequeue();
        notes.Enqueue(DateTime.UtcNow.ToString("HH:mm:ss.fff",Inv)+"   "+message);
    }
    public bool Exists(string key)=>rows.ContainsKey(key);
    public int Probed=>rows.Values.Count(x=>x["alternate"]!=null);
    public void Export()
    {
        var all=rows.OrderBy(r=>r.Key,StringComparer.Ordinal).Select(r=>r.Value).ToArray();
        var review=new{schema="AM4-review-1",scope.firmware,scope.editVersion,approval="pending",mappings=all.Where(Valid).ToArray()};
        Write(Path.Combine(dir,"verified.json"),JsonSerializer.Serialize(review,Readable));
        Write(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(all,Readable));
        string header="status,key,block,model,page,name,identifier,side,kind,channel,scene,value,min,max,units,conditional,expected,address,encoding,reason,firmware,editVersion,choices";
        var fields=header.Split(',');
        var csv=new StringBuilder().AppendLine(header);
        var summary=new StringBuilder().AppendLine($"AM4 Parameter Mapper 0.2.10    AM4 {scope.firmware}    Edit {scope.editVersion}")
            .AppendLine(Counts).AppendLine("Sampled directions only. No production changes. Review every gap.").AppendLine();
        foreach(var r in all){
            csv.AppendLine(string.Join(",",fields.Select(k=>Cell(k=="choices" && r[k] is JsonArray a ?
                string.Join(" | ",a.Select(x=>x.ToString())):r[k]?.ToString()))));
            summary.AppendLine($"{r["status"]}    {r["key"]}    {r["address"]}    {r["reason"]}");
        }
        Write(Path.Combine(dir,"results.csv"),csv.ToString());
        summary.AppendLine().AppendLine("Last navigation events (UTC)");
        foreach(var line in notes)summary.AppendLine(line);
        Write(Path.Combine(dir,"summary.txt"),summary.ToString());
    }
}
