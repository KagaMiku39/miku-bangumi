using System.Reflection;
using System.Text.Json;

static partial class DesktopTests {
    // Corrupted-cache matrix: explicit JSON null in a non-nullable field must be
    // treated as corruption (and fall back to the last good backup), not silently
    // produce an object whose later string.Length/string.StartsWith throws NRE.
    static void ExercisePersistedNullFields(){
        string[] files=["direct-subs.json","direct-subs.json.bak","direct-subs.json.corrupt",
            "direct-plan.json","direct-plan.json.bak","direct-plan.json.corrupt"];
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in files){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var storeLoad=typeof(DirectStore).GetMethod("Load",flags)!;
        var planLoad=typeof(DirectPlanStore).GetMethod("Load",flags)!;
        var storeRecovered=typeof(DirectStore).GetField("recovered",flags)!;
        var planRecovered=typeof(DirectPlanStore).GetField("recovered",flags)!;
        var allSetter=typeof(DirectStore).GetProperty("All",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.GetSetMethod(true)!;
        var oldStoreRecovered=storeRecovered.GetValue(null);
        var oldPlanRecovered=planRecovered.GetValue(null);
        var oldAll=DirectStore.All;
        const string id="813000001";
        static string Subscription(Dictionary<string,object?> fields)=>JsonSerializer.Serialize(
            new Dictionary<string,object?>{{"813000001",fields}});
        static string PlanJson(Dictionary<string,object?> plan)=>JsonSerializer.Serialize(plan);
        Dictionary<string,object?> ValidPlan(){
            var entry=new Dictionary<string,object?>{
                ["SubscriptionId"]=id,["Episode"]=12,["Wave"]=0,["Title"]="good",
                ["Hash"]=new string('a',40),["Source"]="NYAA",
                ["TorrentUrl"]="https://nyaa.si/download/1.torrent",
                ["Magnet"]="magnet:?xt=urn:btih:"+new string('a',40),
                ["Score"]=300,["Size"]=123,["Seeders"]=5,
                ["Sidecar"]=false,["Attempts"]=0,["Failed"]=false,["Deferred"]=false,["LastProgress"]=0.0
            };
            return new Dictionary<string,object?>{
                ["Skipped"]=0,["Active"]=false,["Strategy"]="waves",["NewestFirst"]=true,["Backfill"]=true,
                ["ShowOrder"]=new List<string>{id},
                ["Directions"]=new Dictionary<string,string>{{id,"asc"}},
                ["Queue"]=new List<Dictionary<string,object?>>{entry}
            };
        }
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            allSetter.Invoke(null,new object[]{new Dictionary<string,DirectSubscription>()});
            DirectStore.All[id]=new(){Id=id,Title="good",Query="q",Cover="cover",Updated="u",LastError=""};
            DirectStore.Save();
            Dictionary<string,object?> Row()=>new(){
                ["Id"]=id,["Title"]="poison",["Query"]="q",["Cover"]="cover",["Updated"]="u",
                ["LastError"]="",["Dismissed"]=Array.Empty<int>()
            };
            foreach(string field in new[]{"Query","Cover","Updated","LastError"}){
                var row=Row();row[field]=null;
                File.WriteAllText(files[0],Subscription(row));
                var loaded=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
                Check(loaded.TryGetValue(id,out var sub)&&sub.Title=="good",
                    $"direct store rejects explicit null {field} and recovers backup");
            }
            File.WriteAllText(files[0],Subscription(new(){["Id"]=id,["Title"]="minimal"}));
            var minimal=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            Check(minimal[id].Title=="minimal"&&minimal[id].Cover==""&&minimal[id].Query==""&&
                minimal[id].Updated==""&&minimal[id].LastError=="",
                "direct store keeps defaults for omitted optional fields");

            var validPlan=PlanJson(ValidPlan());
            File.WriteAllText(files[3],validPlan);
            File.WriteAllText(files[4],validPlan);
            var badPlans=new List<(string Name,Action<Dictionary<string,object?>> Corrupt)>{
                ("ShowOrder null entry",p=>p["ShowOrder"]=new object?[]{null}),
                ("Directions null value",p=>p["Directions"]=new Dictionary<string,object?>{{id,null}}),
                ("Strategy null",p=>p["Strategy"]=null)
            };
            foreach(string field in new[]{"Title","Source","TorrentUrl","Magnet"}){
                badPlans.Add(($"{field} null",p=>((Dictionary<string,object?>)((List<Dictionary<string,object?>>)p["Queue"]!)[0])[field]=null));
            }
            foreach(var (name,corrupt) in badPlans){
                var plan=ValidPlan();corrupt(plan);
                File.WriteAllText(files[3],PlanJson(plan));
                var loaded=(DirectPlanState)planLoad.Invoke(null,null)!;
                Check(loaded.Queue.Count==1&&loaded.Queue[0].Title=="good"&&loaded.Strategy=="waves",
                    $"direct plan rejects {name} and recovers backup");
            }
            File.WriteAllText(files[3],PlanJson(new(){
                ["Queue"]=new List<Dictionary<string,object?>>{new(){["SubscriptionId"]=id,["Hash"]=new string('b',40)}}
            }));
            var minimalPlan=(DirectPlanState)planLoad.Invoke(null,null)!;
            Check(minimalPlan.Queue.Count==1&&minimalPlan.Queue[0].Title==""&&minimalPlan.Queue[0].Magnet==""&&
                minimalPlan.Strategy=="waves"&&minimalPlan.ShowOrder!=null&&minimalPlan.Directions!=null,
                "direct plan keeps defaults for omitted optional fields");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
            allSetter.Invoke(null,new object[]{oldAll});
            storeRecovered.SetValue(null,oldStoreRecovered);
            planRecovered.SetValue(null,oldPlanRecovered);
        }
    }
}
