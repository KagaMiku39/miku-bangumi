using System.Text;
using System.Text.Json;

static partial class DesktopTests {
    static async Task SubtitleCases(){
        const string header="\uFEFF1\r\n00:00:01,000 --> 00:00:02,000 X1:20\r\n";
        const string body="12:30 --> 13:00\r\n下一站\r\n\r\n";
        string original=Path.GetFullPath("cue.srt"),copy=Path.GetFullPath("cue-copy.srt");
        File.WriteAllText(original,header+body+"2\n00:00:03,000 --> 00:00:04,000\n结尾");
        Timing.ManualCopy(original,copy,100,false);
        Check(Encoding.UTF8.GetString(File.ReadAllBytes(copy))==header.Replace(",000",",100")+body+"2\n00:00:03,100 --> 00:00:04,100\n结尾",
            "SRT shifts only cue headers, retaining clocks in dialogue, BOM, coordinates and line endings");
        File.Delete(copy);
        foreach(string invalid in new[]{"2\n","2\n00:00:00,00 --> 00:00:01,000","00:00:03,000 --> 00:00:04,0001"}){
            File.WriteAllText(original,header+body+invalid);
            try{Timing.ManualCopy(original,copy,100,false);Check(false,"invalid cue accepted");}
            catch(InvalidDataException){Check(!File.Exists(copy),"invalid cue leaves no partial copy");}
        }
        File.Delete(original);
        const string stem="[SweetSub&VCB-Studio] Test [01][1080p]";
        var data=Encoding.UTF8.GetBytes("[Script Info]\nTitle: Test\n[Events]\nDialogue: 0,0:00:00.01,0:00:00.50,Default,,0,0,0,,字幕");
        var node=new{path="S/"+stem+".chs.ass",mode="100644",type="blob",size=data.Length};
        byte[] Tree(bool truncated,params object[] rows)=>JsonSerializer.SerializeToUtf8Bytes(new{sha=new string('a',40),truncated,tree=rows});
        {
            var voiceFrames=new float[12000];
            var events=new StringBuilder("[Script Info]\nTitle: Example\n[Events]\n");
            var rng=new Random(410);
            string At(int frame)=>TimeSpan.FromMilliseconds(frame*32+2300).ToString(@"h\:mm\:ss\.ff",System.Globalization.CultureInfo.InvariantCulture);
            for(int i=140;i<11900;){
                int end=i+rng.Next(16,78);
                Array.Fill(voiceFrames,.93f,i+5,end-i);
                events.AppendLine($"Dialogue: 0,{At(i)},{At(end)},Default,,0,0,0,,Sample");
                i=end+rng.Next(15,70);
            }
            var assData=Encoding.UTF8.GetBytes(events.ToString());
            var match=Timing.VoiceFit(voiceFrames,assData,default);
            Check(match is {Reliable:true,Segments:6}&&Math.Abs(match.ShiftMs+2140)<40,"voice alignment locates delayed subtitles across all sections");
            var candidate=new SubtitleCatalog.Prepared(new("Test","","chs",assData.Length,Cross:true),assData,null,false);
            Check(SubtitleCatalog.ConfirmSpeech(candidate,match).Verified,"consistent speech can validate an external subtitle");
            Check(!SubtitleCatalog.ConfirmSpeech(candidate,match! with{Spread=500,Reliable=false}).Verified,"inconsistent voice offsets do not retime subtitles");
            Check(Timing.VoiceFit(new float[voiceFrames.Length],assData,default) is not {Reliable:true},"silence cannot validate a subtitle");
            bool CanAlign(Func<int,int> delta){
                var frames=new float[voiceFrames.Length];
                for(int i=0;i<frames.Length;i++){
                    int j=i+delta(i);
                    if(j>=0&&j<frames.Length)frames[j]=voiceFrames[i];
                }
                var fit=Timing.VoiceFit(frames,assData,default);
                Console.WriteLine($"Voice fixture {fit}");
                return SubtitleCatalog.ConfirmSpeech(candidate,fit).Verified;
            }
            Check(CanAlign(i=>i/2000%3-1),"one-frame jitter preserves a stable match");
            Check(!CanAlign(i=>i<1800?90:0),"different opening blocks automatic voice alignment");
            Check(!CanAlign(i=>i%2000<1000?25:-25),"different cut blocks automatic voice alignment");
            Check(!CanAlign(i=>i/1000),"gradual voice drift blocks a fixed offset");
        }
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
        Check(SubtitleCatalog.Key("[VCB] 86 - 01 [1080p]")==("86",1,1)&&SubtitleCatalog.Key("86-01")==null&&
            SubtitleCatalog.Key("86 - 01-12")==null&&SubtitleCatalog.Key("86 - 01 [OVA]")==null,"numeric title 86 preserves range protection");
        byte[] zeroLine=Encoding.UTF8.GetBytes("Dialogue: 0,0:10:48.59,0:10:48.59,CureArca,,0,0,0,,");
        Check(Encoding.UTF8.GetString(Timing.Shift(zeroLine,2300)).Contains("0:10:50.89,0:10:50.89"),"zero duration ASS markers remain invisible");
        var english="[Judas] Test S1 - 01";
        Check(SubtitleCatalog.Choose(english,files) is {Cross:true,Suffix:".chs.ass"},"foreign batch S1 matches first season");
        Check(SubtitleCatalog.Key("Test S01E01")==SubtitleCatalog.Key(english)&&SubtitleCatalog.Key(english)!=null,"SxxExx canonical");
        foreach(var bad in new[]{"Test S2 - 01","Test - 02","Test OVA - 01","Test - 01-12","Test II - 01","Different - 01"})
            Check(SubtitleCatalog.Choose(bad,files)==null,"reject wrong episode or season "+bad);
        var billion=SubtitleCatalog.Parse(SubtitleCatalog.Billion,Tree(false,node with{path="测试番剧/简日双语/01.chs&jpn.ass"}));
        Check(SubtitleCatalog.Choose("测试番剧 - 01",billion) is {Language:"简日"},"folder identifies numbered subtitle");
        Check(Timing.Compare([1,2,3],[4,5,6])==null,"short timeline cannot be verified");
        var onset=Enumerable.Range(0,140).Select(i=>i*3000+(i*i*67%2600)).ToArray();
        Check(Timing.Compare(onset,onset.Select(t=>t+910).ToArray()) is {Reliable:true,ShiftMs:910,Scale:1},"consistent offset");
        bool Accept(Func<int,int,int> transform)=>Timing.Compare(onset,onset.Select(transform).Order().ToArray()) is {Reliable:true,Scale:1};
        Check(Accept((t,i)=>t-1410+i%5*30),"small timestamp jitter");
        Check(!Accept((t,i)=>t+(i>=126?2220:0)),"reject out-of-sync final tenth");
        Check(!Accept((t,i)=>t+(i<14?1220:0)),"reject different introduction");
        Check(!Accept((t,i)=>t+(i>=60&&i<74?1800:0)),"reject inserted scene");
        Check(!Accept((t,i)=>t+i*5),"reject gradual drift");
        Check(!Accept((t,i)=>t+t/1000),"reject framerate change");
        Check(!Accept((t,i)=>t+(i<35?0:i*123)),"opening alone cannot authorize a match");
        Check(Encoding.UTF8.GetString(Timing.Shift(data,910)).Contains("0:00:00.92,0:00:01.41"),"shift ASS start and end");
        try{Timing.Shift(data,-900);Check(false,"negative timestamp");}catch(InvalidDataException){Check(true,"no negative timestamp");}
        string rss="<rss><channel><item><title>Sample (Season 1) [1080p]</title><infoHash>"+new string('b',40)+"</infoHash><size>2.9 GiB</size><seeders>21</seeders><link>https://nyaa.si/download/123.torrent</link></item></channel></rss>";
        Check(Desk.Collections(Encoding.UTF8.GetBytes(rss)) is [{Seeds:21}],"1080p batch");
        foreach(var rejectedFeed in new[]{rss.Replace("1080","2160"),rss.Replace("nyaa.si","nyaa.si.invalid"),rss.Replace("2.9","20.9")})
            Check(Desk.Collections(Encoding.UTF8.GetBytes(rejectedFeed)).Length==0,"reject unapproved link, size or format");
        var folder=Directory.CreateTempSubdirectory("miku-ass-");
        string media=Path.Combine(folder.FullName,stem+".mkv"),sidecar=Path.ChangeExtension(media,"chs.ass"),other=Path.ChangeExtension(media,"zh.srt");
        try{
            File.WriteAllText(media,"fixture");
            string englishRef=Path.ChangeExtension(media,"eng.ass");
            string AssAt(int ms)=>TimeSpan.FromMilliseconds(ms).ToString(@"h\:mm\:ss\.ff");
            string Sample(int shift)=>"[Script Info]\n[Events]\n"+string.Join('\n',onset.Select(t=>$"Dialogue: 0,{AssAt(t+shift)},{AssAt(t+shift+900)},Default,,0,0,0,,Test"));
            File.WriteAllText(englishRef,Sample(910));
            var raw=Encoding.UTF8.GetBytes(Sample(0));
            var verified=SubtitleCatalog.Align(media,entry with{Size=raw.Length,Cross=true},raw,default);
            Check(!SubtitleCatalog.HasSidecar(media)&&verified.Verified&&verified.Fit?.ShiftMs==910&&
                Encoding.UTF8.GetString(verified.Data)==File.ReadAllText(englishRef),"existing English reference verifies Chinese alignment");
            string otherRef=Path.ChangeExtension(media,"ja.ass");
            File.WriteAllText(otherRef,Sample(1210));
            try{Check(!SubtitleCatalog.Align(media,entry with{Size=raw.Length,Cross=true},raw,default).Verified,
                "conflicting reference tracks block automatic write");}
            finally{File.Delete(otherRef);}
            File.Delete(englishRef);
            Check(!SubtitleCatalog.Align(media,entry with{Size=raw.Length,Cross=true},raw,default).Verified,"no reference no automatic cross-version write");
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
            foreach(var file in new[]{media,sidecar,other,Path.ChangeExtension(media,"eng.ass")})File.Delete(file);
            folder.Delete();
        }
    }
}
