static partial class DesktopTests {
    static void ExerciseStateFirstSaveBackup(){
        const string file="state.json",backup=file+".bak",corrupt=file+".corrupt";
        var existed=new HashSet<string>();
        var bytes=new Dictionary<string,byte[]>();
        foreach(var path in new[]{file,backup,corrupt}){
            if(File.Exists(path)){existed.Add(path);bytes[path]=File.ReadAllBytes(path);}
        }
        try{
            foreach(var path in new[]{file,backup,corrupt})if(File.Exists(path))File.Delete(path);
            var first=new State{DownloadsPaused=true};
            first.Save();
            Check(File.Exists(file)&&File.Exists(backup),"the first state save creates both primary and backup");
            var read=State.Read();
            Check(read.DownloadsPaused,"the first saved state is readable");
            File.Delete(backup);
            var legacy=State.Read();
            Check(File.Exists(backup)&&legacy.DownloadsPaused,
                "reading a valid state primary without backup creates the missing backup");
            File.WriteAllText(file,"{ broken state");
            var rescued=State.Read();
            Check(rescued.DownloadsPaused,"a corrupt first state primary recovers from its initial backup");
        }finally{
            foreach(var path in new[]{file,backup,corrupt}){
                if(existed.Contains(path))File.WriteAllBytes(path,bytes[path]);
                else if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
