static partial class DesktopTests {
    static void ExerciseLibraryPrefsRecovery(){
        const string file="library.json",backup=file+".bak",corrupt=file+".corrupt";
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in new[]{file,backup,corrupt}){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in new[]{file,backup,corrupt})if(File.Exists(path))File.Delete(path);
            File.WriteAllText(file,"{ not valid json");
            var fallback=LibraryPrefs.Read();
            Check(fallback.SimplifiedFloor==3&&fallback.Floating&&fallback.ManualNew&&fallback.UpgradeBilingual,
                "corrupt library preferences fall back to safe defaults");
            fallback.Dark=true;fallback.Save();
            Check(File.Exists(corrupt)&&File.Exists(file)&&LibraryPrefs.Read().Dark,
                "saving recovered preferences writes a valid primary and preserves the corrupt copy");
            var good=new LibraryPrefs{Dark=true,SimplifiedFloor=5};
            good.Save();
            File.Copy(file,backup,true);
            File.WriteAllText(file,"{ broken again");
            var rescued=LibraryPrefs.Read();
            Check(rescued.Dark&&rescued.SimplifiedFloor==5,
                "a corrupt primary restores the last successfully saved preferences backup");
            rescued.Dark=false;rescued.Save();
            Check(File.Exists(corrupt)&&File.Exists(backup)&&!LibraryPrefs.Read().Dark&&LibraryPrefs.Read().SimplifiedFloor==5,
                "recovered save keeps the previous backup and preserves another corrupt primary");
        }finally{
            foreach(var path in new[]{file,backup,corrupt}){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
