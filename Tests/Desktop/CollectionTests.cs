using System.Security.AccessControl;
using System.Text;

static partial class DesktopTests {
    internal static async Task CollectionCases(){
        var key=new string('a',40);
        var xt="magnet:?xt=urn:btih:"+key;
        const string tr="udp://open.stealth.si:80/announce";
        string supplied="&tr="+Uri.EscapeDataString(tr);
        Check(Desk.ManualTrackers(xt+supplied,key).SequenceEqual([tr]),"manual preview retains explicitly supplied vetted tracker");
        const string secondTr="udp://tracker.opentrackr.org:1337/announce";
        var allowed=Desk.ManualTrackers(xt+supplied+supplied+"&tr="+secondTr+"&ws=https://example.invalid",key);
        Check(Downloader.PreviewUrl(key,allowed)==xt+supplied+"&tr="+Uri.EscapeDataString(secondTr),"only requested unique trackers in preview");
        foreach(var tail in new[]{"","&tr=bad","&tr=http://localhost/","&tr="+tr+"%3Fkey%3Dsecret",
            "&tr="+tr+"%0A","&tr="+tr+".invalid",supplied+"&xt=urn:btih:"+key,"#"+supplied})
            Check(Desk.ManualTrackers(xt+tail,key).Length==0,"untrusted or ambiguous tracker omitted");
        Check(Desk.ManualTrackers(xt+supplied,new string('b',40)).Length==0,"different hash cannot borrow trackers");
        var raw=Encoding.ASCII.GetBytes($"d8:announce3:old4:infod6:lengthi100e4:name5:a.mkv12:piece lengthi100e6:pieces20:{new string('x',20)}e8:url-list3:olde");
        var original=TorrentGuard.Local(raw);
        var rebound=TorrentGuard.ManualSeed(raw,allowed);
        var text=Encoding.ASCII.GetString(rebound);
        Check(!text.Contains("old")&&text.Contains(tr)&&text.Contains(secondTr)&&TorrentGuard.Local(rebound).Hash==original.Hash,"cached metadata uses current discovery only");
        Check(!Encoding.ASCII.GetString(TorrentGuard.ManualSeed(rebound,[])).Contains("announce"),"bare re-add cannot inherit trackers");
        var restricted=Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(raw).Replace("e8:url-list","7:privatei1ee8:url-list"));
        var clean=TorrentGuard.ManualSeed(restricted,allowed);
        Check(!Encoding.ASCII.GetString(clean).Contains("announce")&&TorrentGuard.Local(clean).Hash==TorrentGuard.Local(restricted).Hash,"private metadata cannot inherit public trackers");
        Check(Desk.ManualTrackers("magnet:?xt=urn:btih:"+new string('A',32)+supplied,new string('0',40)).SequenceEqual([tr]),"base32 identity retained");
        var manual=new Job("2000000000-1","[风铃] 示例番剧",1,"原发布标题",new string('b',40),"folder",Origin:JobOrigin.ManualMagnet);
        var selected=new TorrentFile(1,"片名/示例番剧 - 24.mkv",100,1,1);
        var extra=new TorrentFile(2,"片名/示例番剧 - 12.5.mkv",125,1,1);
        Check(Desk.CollectionFiles(["Show/OVA/示例 特典.mkv"],[])[0] is {Episode:"—",Status:"特典",Missing:false},"parent OVA cannot override generic special");
        Check(Desk.DisplaySeries(manual with{Name="示例番剧 - 12.5话",SelectedEpisode="12.5"})=="示例番剧","half episode with unit");
        Check(Desk.DisplaySeries(manual with{Name="示例番剧 - 24（1080p）",SelectedEpisode="24"})=="示例番剧","fullwidth suffix");
        Check(Desk.WithManualFiles(manual with{Size=100,FileName="片名"},[selected,extra with{priority=0}]) is {ManualVideos:{Length:1},Size:100},"legacy batch folder with one selection");
        Check(Desk.DisplaySeries(manual)=="示例番剧"&&Desk.DisplaySeries(manual with{Name="[原名]"})=="[原名]","display group removed without empty title");
        Check(Desk.WithManualFiles(manual,[selected,extra with{priority=0}]) is {Size:100,SelectedEpisode:"24"} one&&
            one.FileName==selected.name&&one.Folder==manual.Folder&&one.Title==manual.Title&&one.Key==manual.Key,"selected completed file keeps old identity");
        Check(Desk.WithManualFiles(manual,[selected,extra]) is {Size:225,FileName:"",SelectedEpisode:"合集",ManualVideos:{Length:2}},"batch stores selected videos without fake primary file");
        foreach(var bad in new[]{selected with{progress=.99},selected with{size=0},selected with{name="../fake.mkv"},selected with{name="C:/a.mp4"}})
            Check(Desk.WithManualFiles(manual,[bad])==null,"ignore incomplete or unsafe completion "+bad.name);
        Check(Desk.WithManualFiles(manual,[selected,selected])==null&&Desk.WithManualFiles(manual with{FileName="other.mkv"},[selected])==null,"no duplicate or conflicting completion");
        Check(Desk.DisplaySeries(manual with{Name="[风铃] 【示例番剧】 - 24",SelectedEpisode="24"})=="【示例番剧】","keep bracketed title without publisher");
        Check(Desk.CollectionFiles(["示例番剧第12.5话.mkv"],[])[0] is {Episode:"12.5",Missing:false},"attached half episode");
        Check(Desk.WithManualFiles(manual with{FileName="片名"},[selected,extra]) is {ManualVideos:{Length:2},Size:225},"legacy batch folder");
        Check(Desk.WithManualFiles(manual with{FileName="示例番剧 - 24.mkv",SelectedEpisode="12.5"},[selected]) is {SelectedEpisode:"12.5",Size:100},"legacy basename preserves explicit selection");
        Check(Desk.WithManualFiles(manual with{Size=225,SelectedEpisode="特典"},[selected,extra with{name="字幕.ass"}]) is {SelectedEpisode:"特典",Size:100},"legacy total excludes subtitles and retains special");
        Check(Desk.DisplaySeries(manual with{Name="[风铃] 「示例」番剧 - 24",SelectedEpisode="24"})=="「示例」番剧","quoted title separated from group");
        Check(Desk.DisplaySeries(manual with{Name="[风铃] 示例番剧 - 12．5",SelectedEpisode="12.5"})=="示例番剧","fullwidth half suffix");
        Check(Desk.DisplaySeries(manual with{Name="[示例番剧] - 24",SelectedEpisode="24"})=="[示例番剧]","sole bracketed title retained");
        const string title="约会大作战";
        var first=new AliasIndex("1",title);
        var second=new AliasIndex("2",title+" 第二季");
        byte[] Feed(string name)=>Encoding.UTF8.GetBytes($"<rss><channel><item><title>{name} [1080p]</title><infoHash>{new string('a',40)}</infoHash><link>https://nyaa.si/download/777.torrent</link><size>3.1 GiB</size></item></channel></rss>");
        foreach(string single in new[]{"S01E1225","S01 (1225)","S01（1225）","S01_1225","S01_E1225","S01.1225","S01E1222v2","Season 1 Episode 1000","S01 - 1225","S01 [1225]","S01 第1225話","S01 1080 - 12","S01 1080 - 1225","S01 12 - Movie 2025","S01E1225 - 10-bit","S01 1225 - 60 fps","S01 1225 - 5 ch","S01E1225 - 10bitHEVC","S01 1225 - 10-bit版","S01 1225 - 60fpsHEVC","S01 1225 - 5chAAC","S01 1225 - 10GB版","S01 1225 - 10GBHEVC","S01 1225 - 10 GB","S01 1225 - 60fps","S01 1225 - 10bit","S01 1225 - 5.1","S01E1899","S01 1080 - 1899話","S01E1080","S01 1080話","S01_1080話","S01_1080集","S01_1080回","S01 SP1225","S01E128 x264","S01E1225 x265","S01 1225 x264","S01E12 - 2026","S01 2026 - E1225","S01 1080 - E1225","S01E12 - 1080","S01E12 - 1899","S01E1225 - 1080p"})
            Check(Desk.Collections(Feed("Detective Conan "+single)).Length==0,single+" stays out of batches");
        foreach(string pack in new[]{"S01 (2026) H.264","S01 [2026]","S01 [1080]","S01 1920x1080","S01 1079話 - 1080話","S01 1799 - 1800集","S01 全12回","S01 共12回","S01 合计12話","S01 總計 12 集","S01 1080話 - E1225","S01 1080話 - 1800話","S01E1080 - 1081","S01 Episode 1080 - 1081","S01 Ep 1080 - 1081","S01 第 1080 - 1081","S01 1080話,1081話","S01 1080集 1081集","S01E1900+E1901","S01 1900話,1901話","S01 1225,1226","S01 1225+1226","S01 1225 1226","S01E1225+E1226","S01 01-12 GB","S01 01-12 CH","S01 1222-1225 GB","S01 1222-1225 CH","S01 1222-1225 CHS","S01 1080 - 1899","S01 1080-1081","S01 1080-E1225","S01 1080-第1225話","S01 1080至E1225","S01 1366x768","S01 1024x768","S01 1280x1024","S01 426x240","S01 1280x720","S01 1280 × 720","S01E1222-1225","S01E1079-1080","S01E1222 - 1225","S01 E999～1001","S01E1222-E1225","S01 1222-1225 x264","S01 第1222話-第1225話","S01 1222-第1225話","S01 第1222集至1225集","S01E1222v2-E1225","S01 1222-E1225","S01 1222 - EP1225","S01E1225 Complete"})
            Check(Desk.Collections(Feed("Detective Conan "+pack)).Length==1,pack+" remains a batch");
        Check(global::Feed.Analyze("Detective Conan S01E1225 [1080p CHS]").episode==1225,"eligible four-digit release remains a single");
        Check(Desk.Collections(Feed("约会大作战 Season 2 - 03")).Length==0,"a named season plus one episode is not a batch");
        Check(Desk.Collections(Feed("约会大作战 S02E03")).Length==0,"single SxxExx is not a batch");
        Check(Desk.Collections(Feed("约会大作战 S02 01-12 合集")).Length==1,"explicit episode range batch");
        Check(Desk.Collections(Feed("约会大作战 Season 2")).Length==1,"standalone season batch");
        Check(Desk.Collections(Feed("SPY×FAMILY Season 2")).Length==1,"SP in a title is not a special marker");
        Check(Desk.Collections(Feed("SPY×FAMILY Season 2 SP01")).Length==0,"standalone SP remains excluded");
        var batch=Feed("[组] 约会大作战 S02 [01-12] [合集]");
        Check(Desk.BatchMatches(second,batch)&&!Desk.BatchMatches(first,batch),"batch respects season");
        Check(!Desk.BatchMatches(second,Feed("其他作品 S02 [01-12]")),"batch must match title");
        var spring=new AliasIndex("3","我的青春恋爱物语果然有问题");
        Check(Desk.BatchMatches(spring,Feed("我的青春恋爱物语果然有问题 [全集]")),"long title batch");
        var cache=new ReleaseCache((_,_)=>Task.FromResult(new SearchResult([],""){HasBatch=true}),()=>0);
        var result=await cache.Find(second,title,0,default);
        Check(result.HasBatch&&result.EmptyHint.Contains("合集"),"batch-only clue survives aggregation");
        Check((result with{Error="超时"}).EmptyHint.Contains("失败"),"network error takes precedence");
        Check(new SearchResult([],"").EmptyHint.Contains("未找到"),"no match is distinct");
        Job old=new("4-1",title+" 第二季",1,"旧集","hash","folder");
        string[] paths=["合集/约会大作战 S02E01.mkv","合集/约会大作战 S02E02.mkv",
            "合集/约会大作战 S01E01.mkv","合集/SP/约会大作战 S02E03.mkv",
            "合集/约会大作战 S02E02.5.mkv","合集/无编号.mkv","合集/Season 2/约会大作战 - 04.mkv"];
        var files=Desk.CollectionFiles(paths,[old]);
        Check(files[0].Label.Contains("已有")&&!files[0].Missing,"skip same title season and episode");
        Check(files[1].Missing&&files[2].Missing,"season one is distinct from season two");
        Check(files[3].Label.Contains("特典")&&!files[3].Missing,"special directory is opt-in");
        Check(!files[4].Missing&&!files[5].Missing,"unknown and fractional episodes are opt-in");
        Check(files[6].Label.Contains("第2季")&&files[6].Missing,"directory season supplies context");
        Check(Desk.CollectionFiles([paths[0]],[old with{Name="其他作品 第二季"}])[0].Missing,"no collision by episode alone");
        Check(Desk.CollectionFiles([paths[0]],[old with{ExtraLabel="OVA"}])[0].Missing,"a special cannot block a regular episode");
        Check(Desk.CollectionFiles(["合集/S01/约会大作战 S02E01.mkv"],[])[0].Missing==false,"season conflict requires manual choice");
        Check(Desk.CollectionFiles(["约会大作战/Season 02/01.mkv"],[old])[0].Label.Contains("已有"),"named folder with bare episode");
        Check(Desk.CollectionFiles(["约会大作战/Season 02/02.mkv"],[old])[0].Missing,"bare missing episode");
        Check(!Desk.CollectionFiles(["合集/01.mkv"],[old])[0].Missing,"unnamed root is ambiguous");
        Check(Desk.CollectionFiles(["约会大作战 第二季 - 01.mkv"],[old])[0].Label.Contains("已有"),"Chinese season in filename");
        Check(Desk.CollectionFiles([paths[1],paths[1].Replace(".mkv",".mp4")],[]).All(f=>!f.Missing),"duplicate encodes need manual choice");
        var dotted=Desk.CollectionFiles(["SPY×FAMILY/SPY×FAMILY.S02E01.1080p.mkv"],[]);
        Check(dotted[0].Label.Contains("第2季")&&dotted[0].Missing,"dot separated resolution keeps season and episode");
        Check(Desk.CollectionFiles(["SPY×FAMILY/SPY×FAMILY.S02E02.720p.mkv"],[])[0].Missing,"720p separator is not a fractional episode");
        Check(Desk.CollectionFiles(["SPY×FAMILY/SPY×FAMILY.S02E03.1080p.WEB-DL.x265.mkv"],[])[0].Label.Contains("第2季"),"release metadata chain after episode is ignored");
        Check(Desk.CollectionFiles(["Show/Show E01.10bit.mkv"],[])[0] is {Missing:true} ten&&ten.Episode=="季未知 · 01","bit depth after a dot is not a half episode");
        Check(Desk.CollectionFiles(["Show/Show E01.4K.mkv"],[])[0] is {Missing:true} uhd&&uhd.Episode=="季未知 · 01","4K after a dot is not a half episode");
        Check(Desk.CollectionFiles(["Show/01.1080p.mkv"],[])[0] is {Missing:true} bare&&bare.Episode=="季未知 · 01","bare episode with resolution uses the root folder");
        Check(Desk.CollectionFiles(["Show/E01.720p.mkv"],[])[0] is {Missing:true} bareEp&&bareEp.Episode=="季未知 · 01","bare E episode with resolution uses the root folder");
        Check(Desk.CollectionFiles(["Show/Show 12.5.mkv"],[])[0] is {Episode:"12.5",Status:"手选",Missing:false},"half episode stays manual with number");
        Check(files[4] is {Episode:"2.5",Missing:false},"S02E02.5 is a half episode");
        Check(Desk.CollectionFiles(["[SubsPlease] Boku no Kokoro no Yabai Yatsu - 12.5 (1080p) [67210C23].mkv"],[])[0].Episode=="12.5","public half episode title");
        Check(Desk.CollectionFiles(["Show/Show OVA 01.mkv"],[])[0] is {Episode:"OVA",Status:"特典",Missing:false},"OVA not regular episode");
        Job plain=new("5-1","SPY×FAMILY",1,"旧集","hash","folder");
        Check(Desk.CollectionFiles(["SPY×FAMILY/SPY×FAMILY - 01.mkv"],[plain])[0].Label.Contains("已有"),"matching seasonless identifiers");
        var absolute=Desk.CollectionFiles(Enumerable.Range(13,12).Select(n=>$"Batch/[LoliHouse] Yasei no Last Boss ga Arawareta! - {n} [WebRip 1080p HEVC-10bit AAC SRTx2].mkv").ToArray(),[]);
        Check(absolute.Select(f=>f.Episode).SequenceEqual(Enumerable.Range(13,12).Select(n=>$"季未知 · {n}")),"absolute numbering never implies a season");
        foreach(string path in new[]{"示例番剧/13.mkv","Batch/示例番剧 - 13.mkv"}){
            foreach(string season in new[]{"第一季","第二季"}){
                var job=plain with{Name="示例番剧 "+season,Episode=13};
                Check(Desk.CollectionFiles([path],[job])[0] is {Status:"手选",Missing:false,Episode:"季未知 · 13"},"ambiguous season collision");
            }
        }
        Check(Desk.CollectionFiles(["示例番剧/S02/13.mkv"],[plain with{Name="示例番剧",Episode=13}])[0].Status=="手选","unknown job cannot prove season");
        Check(Desk.CollectionFiles(["示例番剧/S01/13.mkv"],[])[0].Episode=="第1季 · 13","long first season");
        foreach(var namedSeason in new[]{"2nd Season","3rd Season","The Final Season","Season 2 Part 2","S02 Part 2"}){
            Check(Desk.Collections(Feed("[组] 月光旅人 "+namedSeason)).Length==1,namedSeason+" is a batch");
        }
        Check(Desk.Collections(Feed("[组] 月光旅人 2nd Season - 03")).Length==0,"2nd Season single episode is not a batch");
        var rangeBatch=Feed("[组] 约会大作战 Season 2 - 01-12");
        Check(Desk.BatchMatches(second,rangeBatch)&&!Desk.BatchMatches(first,rangeBatch),"hyphen range batch keeps the season for matching");
        Check(Desk.BatchMatches(second,Feed("[组] 约会大作战 Season 2 - 01-12 [BD 1080p HEVC]")),"batch clue ignores bracketed release metadata");
        var named=new Job("n-1","月光旅人 2nd Season",1,"旧集","hash","folder");
        Check(Desk.CollectionFiles(["月光旅人/月光旅人 2nd Season - 01.mkv"],[named])[0] is {Missing:false} namedFile&&namedFile.Label.Contains("已有"),"2nd Season job matches its episode file");
        Check(Desk.CollectionFiles(["合集/约会大作战 特别篇 01.mkv"],[old])[0] is {Missing:false} specialA&&specialA.Label.Contains("特典"),"特别篇 is a special");
        Check(Desk.CollectionFiles(["合集/[特别篇] 01.mkv"],[old])[0] is {Missing:false} specialB&&specialB.Label.Contains("特典"),"bracketed 特别篇 is a special");
        Check(Desk.CollectionFiles(["合集/约会大作战 总集篇 01.mkv"],[old])[0] is {Missing:false} specialC&&specialC.Label.Contains("特典"),"总集篇 is a special");
        Check(Desk.Collections(Feed("[组] 月光旅人 The Final Season - 03")).Length==0,"Final Season single episode is not a batch");
        Check(Desk.BatchMatches(new AliasIndex("2","月光旅人 2nd Season"),Feed("[组] 月光旅人 2nd Season - 01-12")),"2nd Season hyphen range batch matches");
        Check(Desk.BatchMatches(second,Feed("[组] 约会大作战 S02 [1080] [Batch]")),"bare 1080 bracket is stripped for the batch clue");
        Check(Desk.CollectionFiles(["Show/Show The Final Season - 01.mkv"],[new Job("f-1","Show The Final Season",1,"旧集","hash","folder")])[0] is {Missing:false} finalEp&&finalEp.Label.Contains("已有"),"Final Season episode file matches its job");
        Check(Desk.CollectionFiles(["Show/Show The Final Season 01-12.mkv"],[])[0] is {Missing:false} finalRange&&finalRange.Label.Contains("手选"),"Final Season episode range stays manual");
    }
}

partial class Desk {
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern nint PreviewKey(nint hwnd,int message,int key,nint flags);
    internal void ExerciseCollectionPreview(){
        ShowInTaskbar=false;Opacity=0;Show();
        ClientSize=LogicalToDeviceUnits(new Size(930,620));
        CalendarView();Application.DoEvents();
        string[] names=["示例番剧 S01E01.mkv","示例番剧 - 13.mkv","示例番剧 S02E01.mkv","示例番剧 OVA 01.mkv","示例番剧 - 12.5.mkv","未标号-"+new string('长',62)+".mkv",..Enumerable.Range(1,6).Select(i=>$"附录 OVA {i:00}.mkv")];
        string files=string.Concat(names.Select(n=>$"d6:lengthi100e4:pathl{Encoding.UTF8.GetByteCount(n)}:{n}ee"));
        var seed=Encoding.UTF8.GetBytes($"d4:infod5:filesl{files}e4:name6:sample12:piece lengthi100e6:pieces240:{new string('x',240)}ee");
        string hash=TorrentGuard.Local(seed).Hash;
        File.WriteAllBytes("sample.torrent",seed);
        const string single="Sample S01E1225.mkv";
        File.WriteAllBytes("single.torrent",Encoding.UTF8.GetBytes(
            $"d4:infod6:lengthi100e4:name{single.Length}:{single}12:piece lengthi100e6:pieces20:01234567890123456789ee"));
        using(var singleTimer=new System.Windows.Forms.Timer{Interval=100}){
            long limit=Environment.TickCount64+5000;
            singleTimer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().LastOrDefault(x=>x.Text=="添加磁链");
                if(dialog==null)return;
                var view=dialog.Controls.OfType<QueueList>().Single(c=>c.CheckBoxes);
                if(!view.Visible&&Environment.TickCount64<limit)return;
                singleTimer.Stop();
                try{
                    DesktopTests.Check(view.Items.Count==1&&view.Items[0].Bounds.Bottom==view.ClientSize.Height&&
                        dialog.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text.StartsWith("1 个视频 · "))&&
                        !dialog.Controls.OfType<SoftButton>().Any(b=>b.Visible&&b.Text is "全选" or "只选缺集"),"single video without batch controls");
                    var submit=dialog.Controls.OfType<SoftButton>().Single(b=>b.Visible&&b.Text=="选择视频");
                    view.Items[0].Checked=true;
                    DesktopTests.Check(submit.Text=="开始下载"&&submit.Enabled,"single video selected");
                    view.Items[0].Checked=false;
                    DesktopTests.Check(submit.Text=="选择视频"&&!submit.Enabled,"single video cleared");
                    using var shot=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save("single.png",System.Drawing.Imaging.ImageFormat.Png);
                }finally{dialog.Close();}
            };
            singleTimer.Start();
            AddDownloadDialog(Path.GetFullPath("single.torrent"));
        }
        state.Jobs["1-1"]=new("1-1","示例番剧 第一季",1,"示例","hash","folder");
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            Application.DoEvents();
            var keys=quarters.Concat(days.Values).ToArray();
            DesktopTests.Check(keys.Length==13&&keys.All(key=>calendarPanel.ClientRectangle.Contains(key.Bounds)&&
                keys.All(other=>key==other||!key.Bounds.IntersectsWith(other.Bounds)))&&
                quarters.Max(q=>q.Bottom)<days.Values.Min(d=>d.Top)&&days.Values.Max(d=>d.Bottom)<calendarGrid.Top,
                "separate season and weekday rows at minimum width");
            using(var header=new Bitmap(calendarPanel.Width,calendarGrid.Top)){
                calendarPanel.DrawToBitmap(header,new Rectangle(Point.Empty,header.Size));
                header.Save(dark?"seasons-dark.png":"seasons-light.png");
            }
            bool checkedPreview=false,submitted=false;
            int phase=0;
            using var timer=new System.Windows.Forms.Timer{Interval=120};
            long end=Environment.TickCount64+6000;
            timer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().LastOrDefault(x=>x.Text=="添加磁链");
                if(dialog==null)return;
                var list=dialog.Controls.OfType<QueueList>().Single(c=>c.CheckBoxes);
                if(dark&&phase<2&&Environment.TickCount64<end){
                    var results=dialog.Controls.OfType<QueueList>().Single(c=>!c.CheckBoxes);
                    if(phase==0){
                        phase++;
                        dialog.Controls.OfType<CollectionField>().Single(c=>c.Visible).Edit.Text="示例番剧";
                        dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="搜索").PerformClick();
                    }else if(results.SelectedItems.Count==1){
                        phase++;
                        using var shot=new Bitmap(dialog.Width,dialog.Height);
                        dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                        shot.Save("search-dark.png",System.Drawing.Imaging.ImageFormat.Png);
                        dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="查看选集").PerformClick();
                    }
                    return;
                }
                if(!list.Visible&&Environment.TickCount64<end)return;
                if(dark&&phase==2&&list.Visible){
                    phase++;
                    dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="返回").PerformClick();
                    DesktopTests.Check(!list.Visible&&dialog.Visible,"return restores source results");
                    dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="查看选集").PerformClick();
                    return;
                }
                timer.Stop();
                try{
                    DesktopTests.Check(list.Visible&&list.Items.Count==12&&list.CheckedItems.Count==0,"batch preview starts unchecked");
                    SoftButton Button(string text)=>dialog.Controls.OfType<SoftButton>().Single(b=>b.Visible&&b.Text==text);
                    var first=list.Items[0].Bounds;
                    Console.WriteLine($"dpi={list.DeviceDpi} first={first} client={list.ClientSize} columns={list.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)}");
                    DesktopTests.Check((list.ClientSize.Height-first.Top)%first.Height==0,"preview ends on a full row");
                    DesktopTests.Check(list.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)<=list.ClientSize.Width,"no horizontal scroll");
                    list.Items[11].EnsureVisible();
                    DesktopTests.Check(list.Items[11].Bounds.Bottom<=list.ClientSize.Height,"last row visible");
                    list.Items[0].EnsureVisible();
                    list.Focus();
                    list.Items[0].Focused=list.Items[0].Selected=true;
                    PreviewKey(list.Handle,0x100,(int)Keys.Down,1);
                    PreviewKey(list.Handle,0x100,(int)Keys.Space,1);
                    DesktopTests.Check(list.CheckedIndices.Cast<int>().SequenceEqual([1]),"Down and Space check only focused row");
                    PreviewKey(list.Handle,0x100,(int)Keys.Space,1);
                    DesktopTests.Check(list.CheckedItems.Count==0,"Space clears focused row");
                    Button("只选缺集").PerformClick();
                    DesktopTests.Check(list.CheckedItems.Count==2&&list.CheckedItems.Cast<ListViewItem>().All(r=>r.SubItems[3].Text=="缺集"),"select missing in both seasons");
                    DesktopTests.Check(Button("添加下载  ·  2 集").Enabled,"selected count enables confirm");
                    var field=dialog.Controls.OfType<CollectionField>().Single(c=>c.Edit.AccessibleName=="保存文件夹");
                    DesktopTests.Check(field.Visible&&field.Edit.BorderStyle==BorderStyle.None&&
                        field.ClientRectangle.Contains(field.Edit.Bounds)&&field.Top>list.Bottom&&list.Scrollable&&list.Columns.Count==4,
                        "rounded native folder field and long-name scroll");
                    field.Edit.Focus();
                    using var shot=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"collection-dark.png":"collection-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"preview dpi {dialog.DeviceDpi}");
                    Button("全选").PerformClick();
                    DesktopTests.Check(list.CheckedItems.Count==12,"select all remains explicit");
                    var consent=dialog.Controls.OfType<SwitchBox>().Single(c=>c.Text=="仍下载已有集");
                    DesktopTests.Check(consent.Visible&&!consent.Checked&&!Button("添加下载  ·  12 集").Enabled,"existing episodes require opt-in after select all");
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"confirm-dark.png":"confirm-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    consent.Checked=true;
                    DesktopTests.Check(Button("添加下载  ·  12 集").Enabled,"explicit permission for existing version");
                    Button("取消全选").PerformClick();
                    DesktopTests.Check(!consent.Checked&&!consent.Visible,"selection change resets permission");
                    Button("只选缺集").PerformClick();
                    field.Edit.Text="CON";
                    Button("添加下载  ·  2 集").PerformClick();
                    DesktopTests.Check(dialog.Visible&&!Button("添加下载  ·  2 集").Enabled&&dialog.Controls.OfType<Label>().Any(c=>c.Text.Contains("有效的文件夹")),
                        "invalid folder leaves preview open for retry");
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"error-dark.png":"error-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    field.Edit.Text="示例番剧";
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"before-dark.png":"before-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    DesktopTests.Check(CheckTarget(Path.Combine(Host.Root,"新目录"))==TargetState.Available,"missing leaf under writable root");
                    var target=Directory.CreateDirectory(Path.Combine(Host.Root,field.Edit.Text));
                    using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
                    var parent=Directory.CreateDirectory(Path.Combine(Host.Root,"受限父目录"));
                    var child=Path.Combine(parent.FullName,"未创建");
                    var inherited=new FileSystemAccessRule(identity.User!,FileSystemRights.CreateFiles,
                        InheritanceFlags.ContainerInherit,PropagationFlags.None,AccessControlType.Deny);
                    var parentAcl=parent.GetAccessControl();
                    parentAcl.AddAccessRule(inherited);
                    try{
                        parent.SetAccessControl(parentAcl);
                        DesktopTests.Check(CheckTarget(child)==TargetState.Inaccessible&&!Directory.Exists(child),
                            "parent denies inherited file creation without creating a directory");
                    }finally{parentAcl.RemoveAccessRuleSpecific(inherited);parent.SetAccessControl(parentAcl);}
                    foreach(var denied in new[]{FileSystemRights.ListDirectory,FileSystemRights.CreateFiles}){
                        var acl=target.GetAccessControl();
                        var rule=new FileSystemAccessRule(identity.User!,denied,AccessControlType.Deny);
                        acl.AddAccessRule(rule);
                        try{
                            target.SetAccessControl(acl);
                            var confirm=Button("添加下载  ·  2 集");
                            confirm.PerformClick();
                            DesktopTests.Check(dialog.Visible&&confirm.Enabled&&field.Edit.Text==target.Name&&
                                dialog.Controls.OfType<Label>().Any(c=>c.Text.Contains("权限")&&c.Text.Contains("重试")),
                                $"denied {denied} keeps selection and same-name retry");
                            dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                            shot.Save(dark?"permission-dark.png":"permission-light.png",System.Drawing.Imaging.ImageFormat.Png);
                        }finally{acl.RemoveAccessRuleSpecific(rule);target.SetAccessControl(acl);}
                    }
                    if(dark){
                        Button("添加下载  ·  2 集").PerformClick();
                        DesktopTests.Check(dialog.DialogResult==DialogResult.OK,"retry immediately after restoring permissions");
                        checkedPreview=true;
                        return;
                    }
                    field.Edit.Text="已有内容";
                    target=Directory.CreateDirectory(Path.Combine(Host.Root,field.Edit.Text));
                    var marker=Path.Combine(target.FullName,"原文件.mkv");
                    File.WriteAllText(marker,"keep");
                    DesktopTests.Check(CheckTarget(marker)==TargetState.Occupied,"regular file is occupied");
                    Button("添加下载  ·  2 集").PerformClick();
                    DesktopTests.Check(dialog.Visible&&dialog.Controls.OfType<Label>().Any(c=>c.Text.Contains("已有内容"))&&
                        File.ReadAllText(marker)=="keep","occupied directory preserves original file");
                    var link=Directory.CreateDirectory(Path.Combine(Host.Root,"链接"));
                    DesktopTests.Check(PlaybackPath.CreateJunction(link.FullName,target.FullName),"isolated junction created");
                    DesktopTests.Check(CheckTarget(Path.Combine(link.FullName,"新目录"))==TargetState.Link,"junction parent rejected");
                    field.Edit.Text=link.Name;
                    Button("添加下载  ·  2 集").PerformClick();
                    DesktopTests.Check(dialog.Visible&&dialog.Controls.OfType<Label>().Any(c=>c.Text.Contains("链接"))&&
                        File.ReadAllText(marker)=="keep","junction rejected without modifying target");
                    field.Edit.Text="新目录";
                    Button("全选").PerformClick();
                    Button("取消全选").PerformClick();
                    DesktopTests.Check(list.CheckedItems.Count==0&&!Button("选择剧集").Enabled,"clear selection disables confirm");
                    list.Pick!(list.Items[0]);
                    DesktopTests.Check(list.CheckedItems.Count==1,"row click toggles one item");
                    checkedPreview=true;
                    Button("取消").PerformClick();
                    DesktopTests.Check(dialog.DialogResult==DialogResult.Cancel,"local cancel closes without opening another seed");
                }finally{dialog.Close();}
            };
            timer.Start();
            if(!dark)AddDownloadDialog(Path.GetFullPath("sample.torrent"));
            else{
                byte[] rss=Encoding.UTF8.GetBytes($"<rss><channel><item><title>示例番剧 S01-S02 [01-12] [合集] [1080p]</title><infoHash>{hash}</infoHash><link>https://nyaa.si/download/777.torrent</link><size>3.1 GiB</size><seeders>12</seeders></item></channel></rss>");
                ChooseCollection(null,(_,_)=>Task.FromResult(rss),(_,_)=>Task.FromResult(seed),
                    (data,id,paths,match,name)=>submitted=data==seed&&id==hash&&match&&name=="示例番剧"&&
                        paths.SequenceEqual(new[]{"sample/"+names[1],"sample/"+names[2]}));
                DesktopTests.Check(submitted,"search to add passes exactly the missing files");
            }
            DesktopTests.Check(checkedPreview&&state.Jobs.Count==1,"isolated selection preserves jobs");
            var previous=state.Jobs["1-1"];
            var oldJob=previous with{Hash=hash.ToUpperInvariant(),Origin=JobOrigin.ManualMagnet,
                ManualVideos=dark?null:["sample/"+names[3],"sample/"+names[4]]};
            state.Jobs[oldJob.Key]=oldJob;
            bool attempted=false;
            long deadline=Environment.TickCount64+5000;
            using var duplicateTimer=new System.Windows.Forms.Timer{Interval=150};
            bool sentMagnet=false;
            if(dark)Downloader.StoreSeed(hash,seed);
            duplicateTimer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().LastOrDefault(x=>x.Text=="添加磁链");
                if(dialog==null)return;
                var view=dialog.Controls.OfType<QueueList>().Single(c=>c.Columns.Count==4);
                if(dark&&!sentMagnet){
                    sentMagnet=true;
                    dialog.Controls.OfType<CollectionField>().Single(c=>c.Visible).Edit.Text="magnet:?xt=urn:btih:"+hash;
                    var parse=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="解析");
                    parse.PerformClick();parse.PerformClick();
                    return;
                }
                if(!view.Visible&&Environment.TickCount64<deadline)return;
                duplicateTimer.Stop();
                try{
                    DesktopTests.Check(view.Visible&&view.Items.Count==12&&dialog.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text.Contains("已添加")),"duplicate preview before submission");
                    var rows=view.Items.Cast<ListViewItem>().ToArray();
                    DesktopTests.Check(dark?rows.All(r=>r.SubItems[3].Text=="未知"):
                        rows.Count(r=>r.SubItems[3].Text=="已选")==2&&rows.Count(r=>r.SubItems[3].Text=="未选")==10,"duplicate reports known selection or unknown");
                    view.Pick?.Invoke(rows[0]);view.Pick?.Invoke(rows[0]);
                    DesktopTests.Check(!dialog.Controls.OfType<SoftButton>().Any(b=>b.Visible&&b.Enabled&&
                        (b.Text.Contains("下载")||b.Text.Contains("全选")||b.Text.Contains("缺集"))),"duplicate cannot select or submit");
                    using var image=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(image,dialog.ClientRectangle);
                    image.Save(dark?"duplicate-dark.png":"duplicate-light.png",System.Drawing.Imaging.ImageFormat.Png);
                }finally{dialog.Close();}
            };
            duplicateTimer.Start();
            ChooseCollection(dark?null:Path.GetFullPath("sample.torrent"),(_,_)=>throw new InvalidOperationException(),
                (_,_)=>throw new InvalidOperationException(),(_,_,_,_,_)=>attempted=true);
            DesktopTests.Check(!attempted&&ReferenceEquals(oldJob,state.Jobs[oldJob.Key]),"duplicate leaves original job untouched");
            state.Jobs[oldJob.Key]=previous;
            state.ExternalJobs[hash.ToUpperInvariant()]="Backup";
            DesktopTests.Check(CollectionAdded(hash),"external same hash is protected");
            state.ExternalJobs.Remove(hash.ToUpperInvariant());
            DesktopTests.Check(!CollectionAdded(hash),"distinct resource remains selectable");
        }
    }
}
