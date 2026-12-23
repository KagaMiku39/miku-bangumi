using System.Text.Json;

static partial class DesktopTests {
    // Same corruption class as checkpoint35, now for state.json. The old checks
    // validated dictionary/record presence but not every non-null field inside
    // Jobs/Groups/Pending/Intents/Switches/Replaced, so explicit JSON null could
    // be loaded and only fail later with NullReferenceException. State.Read must
    // treat it as corrupt and recover the last good .bak.
    static void ExerciseStateNullFields(){
        string[] files=["state.json","state.json.bak","state.json.corrupt"];
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in files){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        const string id="813000012", key=id+"-12";
        string hash=new('a',40);
        static string Root(Dictionary<string,object?> extra){
            var root=new Dictionary<string,object?>{["DownloadsPaused"]=false,["Jobs"]=new Dictionary<string,object?>()};
            foreach(var pair in extra)root[pair.Key]=pair.Value;
            return JsonSerializer.Serialize(root);
        }
        Dictionary<string,object?> Job(string? title="good",string? name="good",string? fileName=""){
            return new(){
                ["Key"]=key,["Name"]=name,["Episode"]=12,["Title"]=title,["Hash"]=hash,
                ["Folder"]="X:\\Anime\\test",["FileName"]=fileName
            };
        }
        Dictionary<string,object?> Series(string? idValue=id,string? group="1",string? name="good"){
            return new(){["Id"]=idValue,["Group"]=group,["Name"]=name};
        }
        Dictionary<string,object?> Entry(string? title="good",string? hashValue=null)=>new(){
            ["Title"]=title,["Hash"]=hashValue??hash,["Url"]="https://nyaa.si/download/1.torrent",
            ["Number"]=12,["Score"]=300,["Size"]=123,["SeriesKey"]="k"
        };
        Dictionary<string,object?> Pending(string? entryTitle="good")=>new(){
            ["Series"]=Series(),["Entry"]=Entry(title:entryTitle)
        };
        Dictionary<string,object?> Intent(string? title="good",string? folder="X:\\Anime\\test",string? releaseTitle="good"){
            var release=new Dictionary<string,object?>{
                ["Source"]="NYAA",["Title"]=releaseTitle,["Hash"]=hash,["TorrentUrl"]="",["Magnet"]="",
                ["Episode"]=12,["Score"]=300,["Size"]=123,["Seeders"]=5
            };
            return new(){
                ["Key"]=key,["SubscriptionId"]=id,["Title"]=title,["Release"]=release,["Folder"]=folder,
                ["Origin"]=0,["Manual"]=false,["PausedAtRequest"]=false,["QueuePaused"]=false,
                ["SeedBacked"]=false,["StartAfterAdd"]=false
            };
        }
        Dictionary<string,object?> Switch(string? lastError="",string? oldTitle="good",string phase="Prepared"){
            var oldJob=Job(title:oldTitle);
            var newJob=Job(title:"new");
            return new(){
                ["OldJob"]=oldJob,["NewJob"]=newJob,["Phase"]=phase,
                ["AttemptUtc"]="2026-12-23T00:00:00Z",["LastError"]=lastError,["Attempt"]=1
            };
        }
        Dictionary<string,object?> Map(string keyName,object? value)=>new(){[keyName]=value};
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            new State{DownloadsPaused=true}.Save();
            var cases=new List<(string Name,Dictionary<string,object?> Extra)>{
                ("Job.Title",Map("Jobs",Map(key,Job(title:null)))),
                ("Job.Name",Map("Jobs",Map(key,Job(name:null)))),
                ("Job.FileName",Map("Jobs",Map(key,Job(fileName:null)))),
                ("Series.Id",Map("Groups",Map(id,Series(idValue:null)))),
                ("Series.Group",Map("Groups",Map(id,Series(group:null)))),
                ("Pending.Entry.Title",Map("Pending",Map(key,Pending(entryTitle:null)))),
                ("Upgrades.Entry.Title",Map("Upgrades",Map(key,Pending(entryTitle:null)))),
                ("DirectAddIntents.Title",Map("DirectAddIntents",Map(key,Intent(title:null)))),
                ("DirectAddIntents.Folder",Map("DirectAddIntents",Map(key,Intent(folder:null)))),
                ("DirectAddIntents.Release.Title",Map("DirectAddIntents",Map(key,Intent(releaseTitle:null)))),
                ("DirectSwitches.LastError",Map("DirectSwitches",Map(key,Switch(lastError:null)))),
                ("DirectSwitches.OldJob.Title",Map("DirectSwitches",Map(key,Switch(oldTitle:null)))),
                ("PastTrials.LastError",Map("PastTrials",new List<object?>{Switch(lastError:null,phase:"Switched")})),
                ("Replaced.Title",Map("Replaced",Map(key,Job(title:null)))),
                ("AutomaticOrder null entry",Map("AutomaticOrder",new List<string?>{null}))
            };
            foreach(var (name,extra) in cases){
                File.WriteAllText(files[0],Root(extra));
                var loaded=State.Read();
                Check(loaded.DownloadsPaused,"state rejects explicit null "+name+" and recovers backup");
            }
            // A missing optional property keeps its declared default; don't reject legacy state.
            File.WriteAllText(files[0],Root(Map("Jobs",Map(key,new Dictionary<string,object?>{
                ["Key"]=key,["Name"]="minimal",["Episode"]=12,["Title"]="minimal",["Hash"]=hash,["Folder"]="X:\\Anime\\minimal"
            }))));
            var minimal=State.Read();
            Check(!minimal.DownloadsPaused&&minimal.Jobs[key].FileName==""&&minimal.Jobs[key].Name=="minimal",
                "state keeps defaults for omitted Job optional fields");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
