static partial class DesktopTests {
    static void ExerciseModeConfigRecovery(){
        const string file="modes.json",backup=file+".bak",corrupt=file+".corrupt";
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in new[]{file,backup,corrupt}){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in new[]{file,backup,corrupt})if(File.Exists(path))File.Delete(path);
            var defaults=ModeConfig.Load();
            Check(defaults.Choice==Choice.Fast&&defaults.FastJobs==12,"missing modes files use the fast defaults");
            var first=new ModeConfig(Choice.Auto,10,2048,6);
            first.Save();
            var second=new ModeConfig(Choice.Quiet,7,4096,4);
            second.Save();
            var current=ModeConfig.Load();
            Check(current.Choice==Choice.Quiet&&current.FastJobs==4&&File.Exists(backup),
                "saving modes keeps the previous valid configuration as backup");
            File.WriteAllText(file,"{ broken mode json");
            var rescued=ModeConfig.Load();
            Check(rescued.Choice==Choice.Auto&&rescued.IdleMinutes==10&&rescued.QuietKiB==2048&&rescued.FastJobs==6,
                "corrupt modes.json restores the last saved backup");
            File.WriteAllText(file,"""{"Choice":0,"IdleMinutes":10,"QuietKiB":2048,"FastJobs":99}""");
            var invalid=ModeConfig.Load();
            Check(invalid.Choice==Choice.Auto&&invalid.FastJobs==6,
                "an out-of-range modes primary also falls back to backup");
            rescued.Save();
            Check(File.Exists(corrupt)&&File.Exists(backup)&&ModeConfig.Load().Choice==Choice.Auto,
                "saving rescued modes preserves the corrupt primary and the previous backup");
        }finally{
            foreach(var path in new[]{file,backup,corrupt}){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
