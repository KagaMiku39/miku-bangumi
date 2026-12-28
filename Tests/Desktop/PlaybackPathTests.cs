using System.Diagnostics;
using System.Text;

static partial class DesktopTests {
    static void RunPlaybackPathCases(){
        string aliasRoot=Path.Combine(Path.GetTempPath(),"Miku-PlaybackAlias-"+Guid.NewGuid().ToString("N"));
        string shortAliasRoot=Path.Combine(Path.GetTempPath(),"pa-"+Guid.NewGuid().ToString("N")[..8]);
        string junctionAliasRoot=Path.Combine(Path.GetTempPath(),"pj-"+Guid.NewGuid().ToString("N")[..8]);
        string caseRoot=Path.Combine(Host.Root,"PlaybackPath-"+Guid.NewGuid().ToString("N")[..8]);
        var aliases=new List<string>();
        string? mediaLink=null;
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

            string edgeDir=Directory.CreateDirectory(Path.Combine(caseRoot,"Edge")).FullName;
            string prefix=Path.GetFullPath(edgeDir)+Path.DirectorySeparatorChar;
            if(250-prefix.Length>=8){
                string edge259=Path.Combine(edgeDir,new string('a',259-prefix.Length-4)+".mkv");
                string edge260=Path.Combine(edgeDir,new string('b',260-prefix.Length-4)+".mkv");
                File.WriteAllText(edge259,"edge-259");File.WriteAllText(edge260,"edge-260");
                Check(edge259.Length==259&&PlaybackPath.ForPlayer(edge259,shortAliasRoot)==Path.GetFullPath(edge259),"259-character path stays unchanged");
                string edgeMapped=PlaybackPath.ForPlayer(edge260,shortAliasRoot);
                aliases.Add(Path.GetDirectoryName(edgeMapped)!);
                Check(edge260.Length==260&&edgeMapped.Length<PlaybackPath.LegacyMaxPath&&File.ReadAllText(edgeMapped)=="edge-260","260-character path is shortened");
            }else Console.WriteLine("SKIP exact 259/260 boundary: base path too long");
            string overlong=Path.Combine(edgeDir,new string('c',205)+".mkv");
            File.WriteAllText(overlong,"overlong");
            Check(PlaybackPath.ForPlayer(overlong,shortAliasRoot)==Path.GetFullPath(overlong),"overlong filename falls back when the mapped path is still too long");

            string physical=Directory.CreateDirectory(Path.Combine(caseRoot,"physical")).FullName;
            string chain=caseRoot;
            foreach(string leaf in new[]{"parent-junction-"+new string('p',55),"第二段 "+new string('q',45),"第三段 "+new string('r',45)})chain=Path.Combine(chain,leaf);
            Directory.CreateDirectory(chain);
            mediaLink=Path.Combine(chain,"media");
            Directory.CreateDirectory(mediaLink);
            Check(PlaybackPath.CreateJunction(mediaLink,physical),"test can make the media folder itself a junction");
            string junctionName=new string('v',120)+".mkv";
            string junctionVideo=Path.Combine(mediaLink,junctionName);
            File.WriteAllText(Path.Combine(physical,junctionName),"junction-fixture");
            string junctionMapped=PlaybackPath.ForPlayer(junctionVideo,junctionAliasRoot);
            aliases.Add(Path.GetDirectoryName(junctionMapped)!);
            Check(junctionVideo.Length>=PlaybackPath.LegacyMaxPath&&junctionMapped.Length<PlaybackPath.LegacyMaxPath&&File.ReadAllText(junctionMapped)=="junction-fixture","media folder that is itself a junction is mapped safely");
            DateTime before=Directory.GetLastWriteTimeUtc(junctionAliasRoot);
            Thread.Sleep(250);
            Check(PlaybackPath.ForPlayer(junctionVideo,junctionAliasRoot)==junctionMapped&&Directory.GetLastWriteTimeUtc(junctionAliasRoot)==before,"alias is reused when the media folder is itself a junction");
        }finally{
            foreach(string dir in aliases.Distinct()){
                try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)Directory.Delete(dir);}catch{}
            }
            try{if(mediaLink!=null&&(File.GetAttributes(mediaLink)&FileAttributes.ReparsePoint)!=0)Directory.Delete(mediaLink);}catch{}
            foreach(string dir in new[]{aliasRoot,shortAliasRoot,junctionAliasRoot}){
                try{if(Directory.Exists(dir))Directory.Delete(dir);}catch{}
            }
            try{if(Directory.Exists(caseRoot))Directory.Delete(caseRoot,true);}catch{}
        }
    }
}
