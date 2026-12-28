using System.Diagnostics;
using System.Text;

static partial class DesktopTests {
    static void RunPlaybackPathCases(){
        string aliasRoot=Path.Combine(Path.GetTempPath(),"Miku-PlaybackAlias-"+Guid.NewGuid().ToString("N"));
        string caseRoot=Path.Combine(Host.Root,"PlaybackPath-"+Guid.NewGuid().ToString("N")[..8]);
        var aliases=new List<string>();
        try{
            string shortDir=Directory.CreateDirectory(Path.Combine(caseRoot,"短路径 目录 & 100%")).FullName;
            string shortFile=Path.Combine(shortDir,"第 12 集 [SC_TC] & 100%.mkv");
            File.WriteAllText(shortFile,"short-fixture");
            Check(PlaybackPath.ForPlayer(shortFile,aliasRoot)==Path.GetFullPath(shortFile),"short playback path stays unchanged");
            Check(!Directory.Exists(aliasRoot),"short playback path creates no alias folder");

            string deep=caseRoot;
            foreach(string leaf in new[]{
                "[Nix-Raws] Tsuihou Sareta Cheat Fuyo Majutsushi wa Kimama na Second Life wo Ouka Suru S01 [CR WEB-DL 1080p AVC AAC][SC_TC]",
                "第二层 目录 & 100% [SC_TC]",
                "第三层 目录 [CR WEB-DL 1080p]"})deep=Path.Combine(deep,leaf);
            Directory.CreateDirectory(deep);
            string videoName="[Nix-Raws] Tsuihou Sareta Cheat Fuyo Majutsushi wa Kimama na Second Life wo Ouka Suru S01E12 [CR WEB-DL 1080p AVC AAC][SC_TC].mkv";
            string file=Path.Combine(deep,videoName),sub=Path.Combine(deep,"同目录 外挂字幕 & 100%.ass");
            byte[] bytes=Encoding.UTF8.GetBytes("long-path-fixture");
            File.WriteAllBytes(file,bytes);
            File.WriteAllText(sub,"long-subtitle");
            Check(Path.GetFullPath(file).Length>=PlaybackPath.LegacyMaxPath,"long fixture exceeds the legacy limit");
            string mapped=PlaybackPath.ForPlayer(file,aliasRoot);
            string aliasDir=Path.GetDirectoryName(mapped)!;
            aliases.Add(aliasDir);
            Check(mapped.Length<PlaybackPath.LegacyMaxPath&&mapped!=Path.GetFullPath(file),"long playback path is shortened");
            Check(File.Exists(mapped)&&File.ReadAllBytes(mapped).SequenceEqual(bytes),"long playback alias opens the same bytes");
            Check(File.Exists(file)&&File.ReadAllBytes(file).SequenceEqual(bytes),"long playback leaves the original file untouched");
            Check(File.ReadAllText(Path.Combine(aliasDir,"同目录 外挂字幕 & 100%.ass"))=="long-subtitle","playback alias keeps sibling files reachable");
            Check((File.GetAttributes(aliasDir)&FileAttributes.ReparsePoint)!=0,"playback alias is a directory junction");
            var resolved=new DirectoryInfo(aliasDir).ResolveLinkTarget(true);
            Check(resolved!=null&&resolved.FullName.TrimEnd('\\').Equals(Path.GetFullPath(deep).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase),"playback alias resolves to the media folder");
            Check(PlaybackPath.ForPlayer(file,aliasRoot)==mapped&&Directory.GetDirectories(aliasRoot).Length==1,"repeated playback reuses one alias");
            string sibling=Path.Combine(deep,"同目录 另一集 [SC_TC].mkv");
            File.WriteAllText(sibling,"sibling-fixture");
            string siblingMapped=PlaybackPath.ForPlayer(sibling,aliasRoot);
            Check(Path.GetDirectoryName(siblingMapped)==aliasDir&&File.ReadAllText(siblingMapped)=="sibling-fixture","adjacent episodes share the same alias folder");

            using(var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(PlaybackPath.ForPlayer(file,aliasRoot)==mapped,"occupied media still maps to its alias");

            ProcessStartInfo? invoked=null;
            Host.Play(file,"PotPlayer",aliasRoot,psi=>invoked=psi);
            string? handed=invoked==null?null:(invoked.UseShellExecute?invoked.FileName:invoked.ArgumentList.Single());
            Check(invoked!=null&&handed==mapped,"Host.Play hands the shortened path to the player");
            invoked=null;
            Host.Play(shortFile,"PotPlayer",aliasRoot,psi=>invoked=psi);
            handed=invoked==null?null:(invoked.UseShellExecute?invoked.FileName:invoked.ArgumentList.Single());
            Check(invoked!=null&&handed==Path.GetFullPath(shortFile),"Host.Play keeps ordinary paths unchanged");

            string other=Directory.CreateDirectory(Path.Combine(caseRoot,"other")).FullName;
            Directory.Delete(aliasDir);
            Check(Directory.Exists(deep)&&File.Exists(file),"removing an alias leaves the media folder untouched");
            Check(PlaybackPath.ForPlayer(file,aliasRoot)==mapped&&File.ReadAllBytes(mapped).SequenceEqual(bytes),"missing alias is recreated on retry");
            Directory.Delete(aliasDir);
            Directory.CreateDirectory(aliasDir);
            Check(PlaybackPath.CreateJunction(aliasDir,other),"test can point the alias at another folder");
            Check(PlaybackPath.ForPlayer(file,aliasRoot)==mapped&&File.ReadAllBytes(mapped).SequenceEqual(bytes),"alias pointing to the wrong folder is replaced");
            Check(new DirectoryInfo(aliasDir).ResolveLinkTarget(true)!.FullName.TrimEnd('\\').Equals(Path.GetFullPath(deep).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase),"repaired alias points back at the media folder");

            string conflictRoot=Path.Combine(Path.GetTempPath(),"Miku-PlaybackConflict-"+Guid.NewGuid().ToString("N"));
            string conflictDir=Path.Combine(conflictRoot,PlaybackPath.AliasName(deep));
            Directory.CreateDirectory(conflictDir);
            string sentinel=Path.Combine(conflictDir,"keep.txt");
            File.WriteAllText(sentinel,"keep");
            Check(PlaybackPath.ForPlayer(file,conflictRoot)==Path.GetFullPath(file)&&File.ReadAllText(sentinel)=="keep","real alias folder is never replaced");
            Directory.Delete(conflictRoot,true);
            string blocker=Path.Combine(Path.GetTempPath(),"Miku-PlaybackBlocker-"+Guid.NewGuid().ToString("N"));
            File.WriteAllText(blocker,"blocker");
            Check(PlaybackPath.ForPlayer(file,blocker)==Path.GetFullPath(file),"alias creation failure falls back to the original path");
            File.Delete(blocker);
            string missing=Path.Combine(deep,new string('缺',100)+".mkv");
            Check(PlaybackPath.ForPlayer(missing,aliasRoot)==Path.GetFullPath(missing),"missing long file is not aliased");
        }finally{
            foreach(string dir in aliases.Distinct()){
                try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)Directory.Delete(dir);}catch{}
            }
            try{if(Directory.Exists(aliasRoot))Directory.Delete(aliasRoot);}catch{}
            try{if(Directory.Exists(caseRoot))Directory.Delete(caseRoot,true);}catch{}
        }
    }
}
