using System.Text;
using System.Text.Json;

static partial class DesktopTests {
    static async Task SubtitleCases(){
        const string stem="[SweetSub&VCB-Studio] Test [01][1080p]";
        var data=Encoding.UTF8.GetBytes("[Script Info]\nTitle: Test\n[Events]\nDialogue: 0,0:00:00.01,0:00:00.50,Default,,0,0,0,,字幕");
        var node=new{path="S/"+stem+".chs.ass",mode="100644",type="blob",size=data.Length};
        byte[] Tree(bool truncated,params object[] rows)=>JsonSerializer.SerializeToUtf8Bytes(new{sha=new string('a',40),truncated,tree=rows});
        var source=SubtitleCatalog.Sweet;
        Check(SubtitleCatalog.Provider(stem)==source&&SubtitleCatalog.Provider("[KitaujiSub] A")==SubtitleCatalog.Kitauji&&
            SubtitleCatalog.Provider("[Other] SweetSub")==null,"subtitle provider only from explicit group");
        foreach(var (group,provider,tag,lang,normalized) in new[]{
            ("Studio GreenTea",SubtitleCatalog.GreenTea,"JPSC","简日","chs"),
            ("Studio GreenTea",SubtitleCatalog.GreenTea,"JPTC","繁日","cht"),
            ("Haruhana",SubtitleCatalog.Haruhana,"chs_jpn","简日","chs"),
            ("Haruhana",SubtitleCatalog.Haruhana,"cht_jpn","繁日","cht"),
            ("Nekomoe kissaten",SubtitleCatalog.Mir,"SC","简中","chs"),
            ("Nekomoe kissaten",SubtitleCatalog.Mir,"TC","繁中","cht"),
            ("Nekomoe kissaten",SubtitleCatalog.Mir,"JPSC","简日","chs")}){
            var name=$"[{group}] Show [01][BDRip]";
            var catalog=SubtitleCatalog.Parse(provider,Tree(false,node with{path=name+"."+tag+".ass"},
                node with{path=name+".JPN.ass"},node with{path=name+".zip"}));
            Check(SubtitleCatalog.Provider(name)==provider&&catalog.Count==1&&
                catalog[name+"."+normalized+".ass"].Language==lang&&catalog.Values.First().Url.EndsWith("."+tag+".ass"),
                $"provider {group} tag {tag} rejects Japanese-only, preserves source URL");
        }
        var files=SubtitleCatalog.Parse(source,Tree(false,node,node with{path="../"+node.path},node with{mode="120000"},
            node with{size=5000000},node with{path="x.exe"},node with{path="bad/../"+node.path}));
        Check(files.Count==1&&files.ContainsKey(stem+".chs.ass")&&!files.ContainsKey(stem.Replace("01","02")+".chs.ass"),"exact episode, regular file, size and extension");
        var entry=files.Single().Value;
        Check(entry.Url.StartsWith("https://raw.githubusercontent.com/SweetSub/SweetSub/")&&entry.Url.Contains("%26"),"allowlisted host and escaped path");
        Check(SubtitleCatalog.Parse(source,Tree(false,node,node with{path="other/"+node.path})).Count==0,"ambiguous release ignored");
        try{SubtitleCatalog.Parse(source,Tree(true,node));Check(false,"truncation rejected");}catch(InvalidDataException){Check(true,"truncation rejected");}
        var folder=Directory.CreateTempSubdirectory("miku-ass-");
        string media=Path.Combine(folder.FullName,stem+".mkv"),sidecar=Path.ChangeExtension(media,"chs.ass"),other=Path.ChangeExtension(media,"zh.srt");
        try{
            File.WriteAllText(media,"fixture");
            async Task Reject(byte[] bytes,CancellationToken token=default){
                try{await SubtitleCatalog.Save(media,entry with{Size=bytes.Length},bytes,token);Check(false,"unexpected write");}
                catch(Exception e)when(e is InvalidDataException or ArgumentException or IOException or OperationCanceledException){}
                Check(!File.Exists(sidecar)&&!Directory.EnumerateFiles(folder.FullName,"*.tmp").Any(),"rejected subtitle leaves no temporary files");
            }
            await Reject(new byte[128]);
            await Reject(Encoding.UTF8.GetBytes("<html>"+new string('x',100)));
            await Reject([..data,..Encoding.UTF8.GetBytes("\n[Fonts]")]);
            await Reject(data,new CancellationToken(true));
            File.WriteAllText(other,"existing");
            await Reject(data);
            File.Delete(other);
            await SubtitleCatalog.Save(media,entry,data,default);
            try{await SubtitleCatalog.Save(media,entry,data,default);Check(false,"no duplicate");}catch(IOException){}
            Check(File.ReadAllText(media)=="fixture"&&File.ReadAllBytes(sidecar).SequenceEqual(data),"preserve video and original subtitle bytes");
        }finally{
            foreach(var file in new[]{media,sidecar,other})File.Delete(file);
            folder.Delete();
        }
    }
}
