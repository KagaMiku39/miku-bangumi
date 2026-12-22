using System.Reflection;

static partial class DesktopTests {
    static void ExerciseDirectStoresFirstSaveBackup(){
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
            DirectStore.Save();
            Check(File.Exists(files[0])&&File.Exists(files[1]),"the first direct-subscription save creates primary and backup");
            var loaded=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            Check(loaded.Count==DirectStore.All.Count,"the first direct-subscription save is readable");
            File.Delete(files[1]);
            var legacySubs=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            Check(File.Exists(files[1])&&legacySubs.Count==DirectStore.All.Count,
                "reading valid subscriptions without backup creates the missing backup");
            File.WriteAllText(files[0],"{ broken subscriptions");
            var rescued=(Dictionary<string,DirectSubscription>)storeLoad.Invoke(null,null)!;
            Check(rescued.Count==DirectStore.All.Count,"a corrupt first direct-subscription primary recovers its initial backup");
            foreach(var path in new[]{files[3],files[4],files[5]})if(File.Exists(path))File.Delete(path);
            DirectPlanStore.Save();
            Check(File.Exists(files[3])&&File.Exists(files[4]),"the first direct-plan save creates primary and backup");
            var plan=(DirectPlanState)planLoad.Invoke(null,null)!;
            Check(plan.ShowOrder.Count==DirectPlanStore.Data.ShowOrder.Count,"the first direct-plan save is readable");
            File.Delete(files[4]);
            var legacyPlan=(DirectPlanState)planLoad.Invoke(null,null)!;
            Check(File.Exists(files[4])&&legacyPlan.ShowOrder.Count==DirectPlanStore.Data.ShowOrder.Count,
                "reading a valid plan without backup creates the missing backup");
            File.WriteAllText(files[3],"{ broken plan");
            var planRescued=(DirectPlanState)planLoad.Invoke(null,null)!;
            Check(planRescued.ShowOrder.Count==DirectPlanStore.Data.ShowOrder.Count,
                "a corrupt first direct-plan primary recovers its initial backup");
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
