string root=Directory.CreateTempSubdirectory("mikandesk-validation-").FullName;
int passed=0;
var empty=Directory.CreateDirectory(Path.Combine(root,"empty")).FullName;
var series=Directory.CreateDirectory(Path.Combine(root,"测试番剧 [2026]")).FullName;
void Check(string folder,string[] files,bool accept){
    try{Recycling.ValidateUnder(root,folder,files);}
    catch(Exception e)when(!accept && (e is InvalidDataException or DirectoryNotFoundException or FileNotFoundException)){
        passed++;return;
    }
    if(!accept)throw new Exception("Accepted unsafe validation");
    passed++;
}
try{
    Check(empty,[],true);
    Check(root,[],false);
    Check(root+"-sibling",[],false);
    Check(Path.Combine(root,"temp","..","empty"),[],false);
    Check(Path.Combine(root,"temp","empty"),[],false);
    Check("empty",[],false);
    foreach(var bad in new[]{"../movie.mkv",@"..\movie.mkv","/root","C:movie","a:b","con.txt","NUL.mkv","x/./movie.mkv","x//a","a ","a.","com1","", "name.!qB", "x/../a", @"\host","dir/file:stream"})
        Check(empty,[bad],false);
    var inner=Directory.CreateDirectory(Path.Combine(series,"[Group] Vol.01")).FullName;
    Check(series,[],false);
    string[] files=["[Group] Vol.01/a.mkv","[Group] Vol.01/b.ass","still-queued.mp4"];
    Check(series,files,true);
    var video=Path.Combine(inner,"a.mkv");
    File.WriteAllText(video,"sample");
    var partial=Path.Combine(inner,"b.ass.!qB");
    File.WriteAllText(partial,"sample");
    void ExpectFiles(string[] names,string[] protect,params string[] expected){
        if(!Recycling.EpisodeFiles(root,series,names,protect).ToHashSet().SetEquals(expected))
            throw new Exception("unexpected episode files");
        passed++;
    }
    void RejectFile(string file){
        try{Recycling.EpisodeFiles(root,series,[file],[]);}
        catch(InvalidDataException){passed++;return;}
        throw new Exception("accepted invalid episode file");
    }
    ExpectFiles(files,[],video,partial);
    ExpectFiles(files,[@"[group] vol.01\A.mkv"],partial);
    ExpectFiles([files[0]],[],video);
    ExpectFiles(["missing.mkv"],[]);
    RejectFile("../outside");
    RejectFile("AUX");
    RejectFile("folder/../movie");
    RejectFile("file:stream");
    RejectFile("bad.!qB");
    Check(series,files,true);
    Check(series+"\\",files,true);
    Check(series,["[group] vol.01/A.MKV",@"[Group] Vol.01\b.ass"],true);
    Check(series,["[Group] Vol.01/a.mkv"],false);
    Check(series,["[Group] Vol.01","[Group] Vol.01/b.ass"],false);
    File.WriteAllText(Path.Combine(inner,"b.ass"),"second copy");
    Check(series,files,false);
    RejectFile(files[1]);
    var extra=Path.Combine(empty,".hidden");
    File.WriteAllText(extra,"isolated dummy");
    File.SetAttributes(extra,FileAttributes.Hidden);
    Check(empty,[],false);
    Check(empty,[".hidden"],true);
    var links=Directory.CreateDirectory(Path.Combine(root,"link-check")).FullName;
    try{
        var alias=Directory.CreateSymbolicLink(Path.Combine(links,"junction"),empty);
        try{Check(links,["junction/.hidden"],false);}
        finally{alias.Delete();}
    }catch(UnauthorizedAccessException){Console.WriteLine("No symlink creation privilege, symlink test skipped");}
    Console.WriteLine($"Recycling path validation passed: {passed}. No shell operations.");
}finally{
    if(Path.GetDirectoryName(root)==Path.TrimEndingDirectorySeparator(Path.GetTempPath())&&Path.GetFileName(root).StartsWith("mikandesk-validation-"))
        Directory.Delete(root,true);
}
// Only the isolated ValidateUnder overload is exercised here.
static class Host { public static string Root=>throw new InvalidOperationException(); }
