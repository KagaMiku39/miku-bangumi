using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

static partial class DesktopTests {
    // REQ-025: library.json and modes.json followed state/direct stores into the
    // backup scheme later, but were left out of the first-save, backfill and
    // corrupted-backup repair fixes. library.json also accepted explicit JSON
    // nulls for non-nullable collections/strings, which crashed later on
    // prefs.Resume/prefs.ManualThrough/prefs.Requested dereferences.
    static void ExerciseLibraryPrefsBackupAndNulls(){
        string[] files=["library.json","library.json.bak","library.json.corrupt"];
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in files){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            var first=new LibraryPrefs{Dark=true,SimplifiedFloor=5,
                ManualThrough=new(){["9101"]=4},LatestOnly=new(){"9101"},Requested=new(){"9101-3"},
                Resume=new(){new string('a',40)},Unsubscribed=new(){["9101"]="旧名称"},
                CalendarSource="mikan",Player="VLC",Engine="Thunder"};
            first.Save();
            Check(File.Exists(files[0])&&File.Exists(files[1]),"the first library-preferences save creates primary and backup");
            var loaded=LibraryPrefs.Read();
            Check(loaded.Dark&&loaded.SimplifiedFloor==5&&loaded.ManualThrough["9101"]==4&&
                loaded.LatestOnly.Contains("9101")&&loaded.Requested.Contains("9101-3")&&
                loaded.Resume.Contains(new string('a',40))&&loaded.Unsubscribed["9101"]=="旧名称"&&
                loaded.CalendarSource=="mikan"&&loaded.Player=="VLC"&&loaded.Engine=="Thunder",
                "the first saved library preferences are readable");
            File.Delete(files[1]);
            var legacy=LibraryPrefs.Read();
            Check(File.Exists(files[1])&&legacy.Dark&&legacy.SimplifiedFloor==5,
                "reading valid library preferences without backup creates the missing backup");
            string good=JsonSerializer.Serialize(first);
            foreach(string field in new[]{"ManualThrough","LatestOnly","Requested","Resume","Unsubscribed","CalendarSource","Player","Engine"}){
                var poison=JsonNode.Parse(good)!.AsObject();
                poison["Dark"]=false;poison["SimplifiedFloor"]=2;poison[field]=null;
                File.WriteAllText(files[0],poison.ToJsonString());
                var read=LibraryPrefs.Read();
                var value=typeof(LibraryPrefs).GetProperty(field)!.GetValue(read);
                Check(read.Dark&&read.SimplifiedFloor==5&&value!=null,
                    "library preferences reject explicit null "+field+" and recover backup");
            }
            foreach(var (field,json) in new (string,string)[]{
                ("LatestOnly","[null]"),("Requested","[null]"),("Resume","[null]"),("Unsubscribed","{\"9101\":null}")}){
                var poison=JsonNode.Parse(good)!.AsObject();
                poison["Dark"]=false;poison["SimplifiedFloor"]=2;poison[field]=JsonNode.Parse(json);
                File.WriteAllText(files[0],poison.ToJsonString());
                var read=LibraryPrefs.Read();
                Check(read.Dark&&read.SimplifiedFloor==5,"library preferences reject null entries in "+field+" and recover backup");
            }
            // A missing property is a legacy file, not corruption: keep safe defaults.
            File.WriteAllText(files[0],"""{"Dark":true,"SimplifiedFloor":5}""");
            var minimal=LibraryPrefs.Read();
            Check(minimal.Dark&&minimal.SimplifiedFloor==5&&minimal.ManualThrough!=null&&minimal.LatestOnly!=null&&
                minimal.Requested!=null&&minimal.Resume!=null&&minimal.Unsubscribed!=null&&
                minimal.CalendarSource=="yuc"&&minimal.Player=="PotPlayer"&&minimal.Engine=="Default",
                "library preferences keep safe defaults for omitted fields");
            File.WriteAllText(files[1],"""{"Dark":false}""");
            File.WriteAllText(files[0],good);
            var primaryWins=LibraryPrefs.Read();
            Check(primaryWins.Dark&&File.ReadAllText(files[1])=="""{"Dark":false}""",
                "a valid library primary keeps a sparse but valid older backup instead of overwriting it");
            File.WriteAllText(files[1],good);
            File.WriteAllText(files[0],good[..(good.Length/2)]);
            var half=LibraryPrefs.Read();
            Check(half.Dark&&half.SimplifiedFloor==5,"a half-written library primary recovers the backup");
            File.WriteAllText(files[0],good);
            File.WriteAllText(files[1],"{ broken backup");
            var repaired=LibraryPrefs.Read();
            File.Delete(files[0]);
            var afterLoss=LibraryPrefs.Read();
            Check(repaired.Dark&&afterLoss.Dark&&afterLoss.SimplifiedFloor==5,
                "a valid library primary repairs a corrupt backup for the next recovery");
            afterLoss.Dark=false;afterLoss.Save();
            var savedRecovered=LibraryPrefs.Read();
            Check(File.Exists(files[0])&&File.Exists(files[1])&&!savedRecovered.Dark&&savedRecovered.SimplifiedFloor==5,
                "saving library preferences recovered without a primary writes both copies");
            File.Delete(files[0]);
            var fromBackup=LibraryPrefs.Read();
            Check(!fromBackup.Dark&&fromBackup.SimplifiedFloor==5,
                "the backup written after recovering without a primary holds the saved library preferences");
            File.WriteAllText(files[0],"{ broken primary");
            File.WriteAllText(files[1],"{ broken backup");
            int logBefore=File.Exists("同步记录.txt")?File.ReadAllLines("同步记录.txt").Length:0;
            var damaged=LibraryPrefs.Read();
            var logLines=File.Exists("同步记录.txt")?File.ReadAllLines("同步记录.txt"):Array.Empty<string>();
            Check(!damaged.Dark&&damaged.SimplifiedFloor==3&&damaged.ManualThrough!=null&&damaged.LatestOnly!=null&&
                damaged.Requested!=null&&damaged.Resume!=null&&damaged.Unsubscribed!=null&&
                damaged.CalendarSource=="yuc"&&damaged.Player=="PotPlayer"&&damaged.Engine=="Default"&&
                File.ReadAllText(files[0])=="{ broken primary"&&File.ReadAllText(files[1])=="{ broken backup"&&
                logLines.Length==logBefore+1&&logLines[^1].Contains("偏好文件不可读且没有可用备份"),
                "library preferences with both copies corrupt keep safe defaults, log the loss and leave the damaged files until saving");
            damaged.Dark=true;damaged.Save();
            Check(File.ReadAllText(files[2])=="{ broken primary"&&File.Exists(files[1])&&LibraryPrefs.Read().Dark,
                "saving after a double library corruption preserves the damaged primary and writes a valid backup");
            File.WriteAllText(files[0],"{ broken again");
            var again=LibraryPrefs.Read();
            Check(again.Dark&&again.CalendarSource=="yuc"&&again.ManualThrough!=null,
                "a recovered library save survives another primary corruption via its repaired backup");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }

    static void ExerciseModeConfigBackupAndCorruption(){
        string[] files=["modes.json","modes.json.bak","modes.json.corrupt"];
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in files){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            var first=new ModeConfig(Choice.Auto,10,2048,6,false,false,true);
            first.Save();
            Check(File.Exists(files[0])&&File.Exists(files[1]),"the first mode-config save creates primary and backup");
            var loaded=ModeConfig.Load();
            Check(loaded.Choice==Choice.Auto&&loaded.IdleMinutes==10&&loaded.QuietKiB==2048&&loaded.FastJobs==6&&
                !loaded.RecentFirst&&!loaded.IdleBoost&&loaded.Adaptive,"the first saved mode config is readable");
            File.Delete(files[1]);
            var legacy=ModeConfig.Load();
            Check(File.Exists(files[1])&&legacy.Choice==Choice.Auto&&legacy.IdleMinutes==10&&legacy.FastJobs==6,
                "reading valid mode config without backup creates the missing backup");
            string good=File.ReadAllText(files[0]);
            File.WriteAllText(files[0],good[..(good.Length/2)]);
            var half=ModeConfig.Load();
            Check(half.Choice==Choice.Auto&&half.IdleMinutes==10&&half.QuietKiB==2048&&half.FastJobs==6,
                "a half-written mode config recovers the backup");
            File.WriteAllText(files[0],good);
            File.WriteAllText(files[1],"{ broken backup");
            var repaired=ModeConfig.Load();
            File.Delete(files[0]);
            var afterLoss=ModeConfig.Load();
            Check(repaired.Choice==Choice.Auto&&afterLoss.Choice==Choice.Auto&&afterLoss.FastJobs==6,
                "a valid mode config repairs a corrupt backup for the next recovery");
            var changed=afterLoss with{Choice=Choice.Quiet};
            changed.Save();
            var savedRecovered=ModeConfig.Load();
            Check(File.Exists(files[0])&&File.Exists(files[1])&&savedRecovered.Choice==Choice.Quiet&&savedRecovered.FastJobs==6,
                "saving mode config recovered without a primary writes both copies");
            File.Delete(files[0]);
            var fromBackup=ModeConfig.Load();
            Check(fromBackup.Choice==Choice.Quiet&&fromBackup.FastJobs==6,
                "the backup written after recovering without a primary holds the saved mode config");
            File.WriteAllText(files[0],good);
            File.WriteAllText(files[1],"""{"Choice":1}""");
            var primaryWins=ModeConfig.Load();
            Check(primaryWins.Choice==Choice.Auto&&primaryWins.FastJobs==6&&primaryWins.IdleMinutes==10&&
                File.ReadAllText(files[1])=="""{"Choice":1}""",
                "a valid mode config keeps a sparse but valid older backup instead of overwriting it");
            File.WriteAllText(files[1],good);
            // The settings dialog rebuilds ModeConfig with `new`, which drops
            // the private recovered flag; saving must still preserve the
            // damaged primary and keep the good backup usable.
            File.WriteAllText(files[0],"{ broken settings primary");
            var loadedAgain=ModeConfig.Load();
            var rebuilt=new ModeConfig(loadedAgain.Choice,loadedAgain.IdleMinutes,loadedAgain.QuietKiB,loadedAgain.FastJobs,
                loadedAgain.RecentFirst,loadedAgain.IdleBoost,loadedAgain.Adaptive) with{Choice=Choice.Quiet};
            rebuilt.Save();
            Check(File.Exists(files[2])&&File.ReadAllText(files[2])=="{ broken settings primary"&&ModeConfig.Load().Choice==Choice.Quiet,
                "a rebuilt mode config still preserves a corrupt primary instead of overwriting the good backup");
            File.WriteAllText(files[0],"{ broken after settings save");
            var afterRebuild=ModeConfig.Load();
            Check(afterRebuild.Choice==Choice.Auto&&afterRebuild.FastJobs==6&&afterRebuild.IdleMinutes==10,
                "saving a rebuilt mode config keeps the previous good backup usable after another primary corruption");
            File.WriteAllText(files[0],"{ broken mode primary");
            File.WriteAllText(files[1],"{ broken mode backup");
            int logBefore=File.Exists("同步记录.txt")?File.ReadAllLines("同步记录.txt").Length:0;
            var damaged=ModeConfig.Load();
            var logLines=File.Exists("同步记录.txt")?File.ReadAllLines("同步记录.txt"):Array.Empty<string>();
            Check(damaged.Choice==Choice.Fast&&damaged.IdleMinutes==5&&damaged.QuietKiB==1024&&damaged.FastJobs==12&&
                File.ReadAllText(files[0])=="{ broken mode primary"&&File.ReadAllText(files[1])=="{ broken mode backup",
                "mode config with both copies corrupt falls back to the safe defaults and leaves both files until saving");
            Check(logLines.Length==logBefore+1&&logLines[^1].Contains("模式配置不可读且没有可用备份"),
                "a double mode-config corruption is recorded visibly in the sync log");
            damaged.Save();
            Check(File.ReadAllText(files[2])=="{ broken mode primary"&&File.Exists(files[1])&&ModeConfig.Load().Choice==Choice.Fast,
                "saving after a double mode-config corruption preserves the damaged primary and writes a valid backup");
            File.WriteAllText(files[0],"{ broken again");
            var again=ModeConfig.Load();
            Check(again.Choice==Choice.Fast&&again.IdleMinutes==5&&again.QuietKiB==1024&&again.FastJobs==12,
                "a recovered mode-config save survives another primary corruption via its repaired backup");
            // A rebuilt object (recovered flag lost) after both copies were
            // corrupt must still preserve the damaged primary and rebuild the
            // backup so one more primary corruption recovers.
            File.WriteAllText(files[0],"{ broken combo primary");
            File.WriteAllText(files[1],"{ broken combo backup");
            var combo=ModeConfig.Load();
            var comboRebuilt=new ModeConfig(combo.Choice,combo.IdleMinutes,combo.QuietKiB,combo.FastJobs,
                combo.RecentFirst,combo.IdleBoost,combo.Adaptive) with{Choice=Choice.Auto,IdleMinutes=20};
            comboRebuilt.Save();
            File.WriteAllText(files[0],"{ broken combo again");
            var comboAgain=ModeConfig.Load();
            Check(File.Exists(files[2])&&File.ReadAllText(files[2])=="{ broken combo primary"&&
                comboAgain.Choice==Choice.Auto&&comboAgain.IdleMinutes==20&&comboAgain.FastJobs==12,
                "a rebuilt mode config after a double corruption preserves the damaged primary and rebuilds its backup");
            // With no primary and only a damaged backup there is no corrupt
            // primary to keep; saving must still rebuild both usable copies.
            File.Delete(files[0]);File.Delete(files[2]);
            File.WriteAllText(files[1],"{ broken orphan backup");
            var orphan=ModeConfig.Load();
            var orphanChanged=orphan with{Choice=Choice.Quiet,IdleMinutes=30};
            orphanChanged.Save();
            Check(!File.Exists(files[2])&&File.Exists(files[0])&&File.Exists(files[1])&&
                ModeConfig.Load().Choice==Choice.Quiet&&ModeConfig.Load().IdleMinutes==30,
                "saving mode config with only a damaged backup rebuilds both copies without a corrupt primary copy");
            File.WriteAllText(files[0],"{ broken orphan again");
            Check(ModeConfig.Load().Choice==Choice.Quiet&&ModeConfig.Load().IdleMinutes==30,
                "the rebuilt mode-config backup after a missing primary is usable");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }

    static void ExerciseStateBackupRepairAndNullCollections(){
        string[] files=["state.json","state.json.bak","state.json.corrupt"];
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in files){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            new State{DownloadsPaused=true,AutomaticOrder=new(){"x"}}.Save();
            Check(File.Exists(files[0])&&File.Exists(files[1]),"the first state save creates primary and backup");
            string good=File.ReadAllText(files[0]);
            File.WriteAllText(files[0],"{}");
            var empty=State.Read();
            Check(empty.DownloadsPaused,"a structurally empty state primary is rejected in favor of the backup");
            File.WriteAllText(files[0],good);
            File.WriteAllText(files[1],"{ broken state backup");
            var repaired=State.Read();
            File.Delete(files[0]);
            State? afterLoss=null;
            try{afterLoss=State.Read();}catch(Exception ex)when(ex is JsonException or InvalidDataException){}
            Check(repaired.DownloadsPaused&&afterLoss is {DownloadsPaused:true},
                "a valid state primary repairs a corrupt backup for the next recovery");
            File.WriteAllText(files[0],good);
            File.WriteAllText(files[1],"""{"DownloadsPaused":false,"Jobs":{}}""");
            var primaryWins=State.Read();
            Check(primaryWins.DownloadsPaused&&File.ReadAllText(files[1])=="""{"DownloadsPaused":false,"Jobs":{}}""",
                "a valid state primary keeps a sparse but valid older backup instead of overwriting it");
            File.WriteAllText(files[1],good);
            string hash=new('b',40);
            foreach(var (name,primary) in new (string,string)[]{
                ("Covered null entry","{\"DownloadsPaused\":false,\"Jobs\":{},\"Covered\":[null]}"),
                ("Blocked null entry","{\"DownloadsPaused\":false,\"Jobs\":{},\"Blocked\":[null]}"),
                ("ExternalJobs null value","{\"DownloadsPaused\":false,\"Jobs\":{},\"ExternalJobs\":{\""+hash+"\":null}}")}){
                File.WriteAllText(files[0],primary);
                var read=State.Read();
                Check(read.DownloadsPaused,"state rejects "+name+" and recovers backup");
            }
            File.WriteAllText(files[0],good[..(good.Length/2)]);
            var half=State.Read();
            Check(half.DownloadsPaused,"a half-written state primary recovers the backup");
            File.WriteAllText(files[0],"{ broken state");
            File.WriteAllText(files[1],"{ broken backup");
            State? blocked=null;Exception? failure=null;
            try{blocked=State.Read();}catch(Exception ex)when(ex is JsonException or InvalidDataException){failure=ex;}
            Check(blocked==null&&failure!=null&&File.ReadAllText(files[0])=="{ broken state"&&File.ReadAllText(files[1])=="{ broken backup",
                "state with both copies corrupt refuses to load into an empty state and leaves both files untouched");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }

    static void ExerciseDirectStoresBackupRepairAndBothCorrupt(){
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
        var oldStoreRecovered=storeRecovered.GetValue(null);
        var oldPlanRecovered=planRecovered.GetValue(null);
        try{
            foreach(var path in files)if(File.Exists(path))File.Delete(path);
            File.WriteAllText(files[0],"{}");
            File.WriteAllText(files[1],"{ broken subs backup");
            var repairedSubs=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            File.Delete(files[0]);
            Dictionary<string,DirectSubscription>? afterSubsLoss=null;
            try{afterSubsLoss=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;}
            catch(TargetInvocationException ex)when(ex.InnerException is JsonException or InvalidDataException){}
            Check(repairedSubs.Count==0&&afterSubsLoss!=null,
                "a valid direct-subscription primary repairs a corrupt backup for the next recovery");
            File.WriteAllText(files[3],"{}");
            File.WriteAllText(files[4],"{ broken plan backup");
            var repairedPlan=(DirectPlanState)planLoad.Invoke(null,null)!;
            File.Delete(files[3]);
            DirectPlanState? afterPlanLoss=null;
            try{afterPlanLoss=(DirectPlanState)planLoad.Invoke(null,null)!;}
            catch(TargetInvocationException ex)when(ex.InnerException is JsonException or InvalidDataException){}
            Check(repairedPlan.ShowOrder!=null&&afterPlanLoss!=null,
                "a valid direct-plan primary repairs a corrupt backup for the next recovery");
            File.WriteAllText(files[0],"{\"813000001\":{\"Id\":\"813000001\",\"Title\":\"good\"}}");
            File.WriteAllText(files[1],"{}");
            var subsPrimary=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            Check(subsPrimary.Count==1&&subsPrimary["813000001"].Title=="good"&&File.ReadAllText(files[1])=="{}",
                "a valid direct-subscription primary keeps a sparse but valid older backup instead of overwriting it");
            File.WriteAllText(files[3],"{\"Skipped\":1}");
            File.WriteAllText(files[4],"{}");
            var planPrimary=(DirectPlanState)planLoad.Invoke(null,null)!;
            Check(planPrimary.Skipped==1&&File.ReadAllText(files[4])=="{}",
                "a valid direct-plan primary keeps a sparse but valid older backup instead of overwriting it");
            File.WriteAllText(files[0],"{ broken subs primary");
            File.WriteAllText(files[1],"{ broken subs backup");
            Exception? subsFailure=null;
            try{storeLoad.Invoke(null,null);}catch(TargetInvocationException ex)when(ex.InnerException is JsonException or InvalidDataException){subsFailure=ex.InnerException;}
            Check(subsFailure!=null&&File.ReadAllText(files[0])=="{ broken subs primary"&&File.ReadAllText(files[1])=="{ broken subs backup",
                "direct subscriptions with both copies corrupt refuse to load and keep both files");
            File.WriteAllText(files[3],"{ broken plan primary");
            File.WriteAllText(files[4],"{ broken plan backup");
            Exception? planFailure=null;
            try{planLoad.Invoke(null,null);}catch(TargetInvocationException ex)when(ex.InnerException is JsonException or InvalidDataException){planFailure=ex.InnerException;}
            Check(planFailure!=null&&File.ReadAllText(files[3])=="{ broken plan primary"&&File.ReadAllText(files[4])=="{ broken plan backup",
                "direct plans with both copies corrupt refuse to load and keep both files");
        }finally{
            foreach(var path in files){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
            storeRecovered.SetValue(null,oldStoreRecovered);
            planRecovered.SetValue(null,oldPlanRecovered);
        }
    }
}
