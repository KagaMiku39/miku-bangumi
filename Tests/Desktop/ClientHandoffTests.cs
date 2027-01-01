using System.Security.Cryptography;
using System.Text;

static partial class DesktopTests {
    static void CheckAdaptiveAndClients(){
        var ep=new Episode("k","id","示例",4,"【示例字幕组】示例 - 04 [WEB-DL 1080p HEVC 10bit][简日双语 内封 ASS]","",null,null);
        var playbackMeta=Desk.PlaybackInfo(ep);
        Check(new[]{"04","1080p","WEB-DL","HEVC","10 bit"}.All(playbackMeta.Main.Contains)&&new[]{"示例字幕组","简日双语","内封","ASS"}.All(playbackMeta.Detail.Contains),"episode release and subtitle tags");
        var side=new Job("k","示例",4,"","", "",Local:true,FileName:"[ASW] Example 04 BDRip 720p.mkv"){SubtitleGroup="字幕团队",SubtitleLanguage="简日"};
        playbackMeta=Desk.PlaybackInfo(ep with{Title="示例",Job=side});
        Check(playbackMeta.Detail.Contains("发布 ASW")&&playbackMeta.Detail.Contains("外挂 简日 · 字幕团队")&&playbackMeta.Main.Contains("蓝光")&&playbackMeta.Main.Contains("720p"),"distinguish encode group from subtitle group");
        Check(Desk.PlaybackInfo(ep with{Title="平凡的简单生活 04"}).Detail=="发布信息未标注","unknown subtitle metadata stays unknown");
        Check(Desk.SafeDownloadName("示例 01")&&!new[]{"..","a\\b","nul.mkv","C:","x.","a/b",""}.Any(Desk.SafeDownloadName),"manual target must be a safe folder name");
        var engine=new AdaptiveSlots();
        var config=new ModeConfig(FastJobs:1,Adaptive:true);
        Check(config.Get(true).Jobs==1&&config.Get(false).Jobs==1&&engine.Limit(1)==1,"single slot in all modes");
        var defaults=new ModeConfig();
        Check(defaults.Adaptive&&defaults.Choice==Choice.Fast&&defaults.Get(true) is {Down:0,Jobs:12},
            "fresh installs use full speed and an adaptive 12-slot ceiling");
        Transfer Row(int n,int active,long rate)=>new(n.ToString("x40"),"测试",n<=active?"downloading":"queuedDL",0,n<=active?rate:0,"","",100,priority:n);
        void Pass(int from,int to,int active,long rate,int cap=12){
            for(int n=from;n<=to;n+=3)engine.Observe(Enumerable.Range(1,15).Select(i=>Row(i,active,rate)),cap,n*1000L);
        }
        Pass(0,18,4,1<<20);
        Check(engine.Limit(12)==4,"warmup leaves four slots");
        Pass(21,21,4,1<<20);
        Check(engine.Limit(12)==6,"first two probe slots");
        Pass(24,42,6,1<<18);
        Check(engine.Limit(12)==4,"backs off on throughput regression");
        Pass(45,87,4,1<<20);
        Check(engine.Limit(12)==4,"probe cooldown");
        engine.Reset();Pass(0,21,4,0,7);Pass(24,45,6,0,7);
        Check(engine.Limit(12)==7,"stalled probes honor cap");
        engine.Observe([Row(1,1,0)],12,48000);
        Check(engine.Limit(12)==4,"queue drain resets probe");
        Pass(0,18,4,0);Pass(60,66,4,0);
        Check(engine.Limit(12)==4,"sample gap cannot trigger a probe");
        engine.Reset();
        for(int n=0;n<=21;n+=3)
            engine.Observe(Enumerable.Range(1,12).Select(i=>i==4?Row(i,4,0) with{state="metaDL"}:Row(i,4,1<<20)),12,n*1000L);
        Check(engine.Limit(12)==6,"magnet metadata occupies a slot and cannot block the queue probe");
        Pass(24,24,5,1<<18);
        Pass(27,42,6,1<<18);
        Check(engine.Limit(12)==4,"brief promotion delay preserves the comparison baseline");
        engine.Reset();
        for(int n=0;n<=21;n+=3)
            engine.Observe(Enumerable.Range(1,12).Select(i=>i<=4?Row(i,4,0):Row(i,4,0) with{state="stoppedDL"}),12,n*1000L);
        Check(engine.Limit(12)==4,"stopped magnets never trigger a probe");
        var meta="d6:lengthi16384e4:name8:test.mkv12:piece lengthi16384e6:pieces20:12345678901234567890e";
        var hash=Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(meta)));
        var torrent=Encoding.ASCII.GetBytes("d4:info"+meta+"e");
        var item=new ClientItem("测试\r\n第10集",hash,Path.Combine(Host.Root,"测试"));
        Check(item.Magnet=="magnet:?xt=urn:btih:"+hash&&!item.Name.Contains('\n'),"canonical magnet and one-line title");
        Check(item.Arguments(ExternalKind.Thunder).SequenceEqual([item.Magnet,"-StartType:magnet"])&&item.Arguments(ExternalKind.BitComet).SequenceEqual(["--url",item.Magnet]),"client magnet fallback");
        string seed=Downloader.Cache(hash);
        Directory.CreateDirectory(Path.GetDirectoryName(seed)!);
        File.WriteAllText(seed,"invalid");
        Check(item.Seed()==null,"reject corrupt cache");
        var qb=Path.GetFullPath(Path.Combine("qb","profile","qBittorrent","data","BT_backup",hash+".torrent"));
        Directory.CreateDirectory(Path.GetDirectoryName(qb)!);
        File.WriteAllBytes(qb,torrent);
        var bc=ExternalKind.BitComet;
        Check(item.Arguments(bc).SequenceEqual([qb,"--output",item.Folder(bc)])&&
            item.Arguments(ExternalKind.Thunder).SequenceEqual([qb,"-StartType:torrent"]),"validated qB metadata preferred without silent switches");
        var mismatch=new ClientItem("Other",new string('e',40));
        File.WriteAllBytes(Downloader.Cache(mismatch.Hash),torrent);
        Check(mismatch.Seed()==null,"reject different info hash");
        var output=ClientItem.ListText([item,mismatch],bc);
        Check(output.Contains(item.Original)&&output.Contains(item.Folder(bc))&&output.Contains(mismatch.Magnet)&&
            item.Folder(bc)!=item.Folder(ExternalKind.Thunder),"export folder and magnet per task");
        File.WriteAllText(Path.Combine(item.PrepareFolder(bc),"existing.txt"),"original");
        bool refused=false;try{item.PrepareFolder(bc);}catch(IOException){refused=true;}
        Check(refused,"never overwrite existing external data");
        var job=new Job("123-1","测试",1,"",hash,item.Original);
        Check(Desk.ForClient(job with{Local=true},null)==null&&Desk.ForClient(job,Row(1,1,0) with{progress=1})==null&&
            Desk.ForClient(job with{Origin=JobOrigin.ManualMagnet,Folder=Path.Combine(Host.Root,"合集_aa")},null)==null,"exclude local, finished and partial collection jobs");
    }
}
partial class Desk {
    internal void ExerciseClients(){
        Show();Switch(false);
        var total=state.Jobs.Count;int inspected=0;
        void Inspect(Form owner,int expected){
            var f=owner.OwnedForms.Single(form=>form.Text=="外部下载");
            var picker=f.Controls.OfType<ChoiceBar>().Single();
            string PathBox()=>f.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TextBox>()).Single(t=>t.AccessibleName=="建议目录").Text;
            SoftButton Button(string text)=>f.Controls.OfType<SoftButton>().Single(b=>b.Text==text);
            picker.Controls.OfType<SoftButton>().Single(b=>b.Text=="比特彗星").PerformClick();
            var before=PathBox();
            DesktopTests.Check(before.Contains("比特彗星")&&Button("打开比特彗星").Enabled&&Button("导出 TXT").Enabled,"BitComet preview controls");
            picker.Controls.OfType<SoftButton>().Single(b=>b.Text=="迅雷").PerformClick();
            DesktopTests.Check(PathBox()!=before&&PathBox().Contains("迅雷")&&Button("打开迅雷").Enabled,"Thunder picker changes target");
            if(expected>1){
                before=PathBox();Button("›").PerformClick();
                DesktopTests.Check(PathBox()!=before&&Button("复制全部磁链").Enabled,"next selected download");
            }
            var buttons=f.Controls.OfType<SoftButton>().ToArray();
            DesktopTests.Check(buttons.All(b=>f.ClientRectangle.Contains(b.Bounds)&&!buttons.Any(t=>t!=b&&t.Bounds.IntersectsWith(b.Bounds))),"no overlapping external buttons");
            inspected++;Button("关闭").PerformClick();
        }
        BeginInvoke((Action)(()=>{
            var add=OwnedForms.Single(f=>f.Text=="添加磁链");
            add.Controls.OfType<CollectionField>().Select(c=>c.Edit).Single(b=>b.AccessibleName=="磁链或番名").Text="magnet:?xt=urn:btih:"+new string('a',40)+"&dn=sample&tr=https://invalid.invalid/";
            add.BeginInvoke((Action)(()=>Inspect(add,1)));
            add.Controls.OfType<SoftButton>().Single(b=>b.Text=="外部下载…").PerformClick();
            add.Close();
        }));
        AddDownloadDialog();
        SelectJobs(true);
        BeginInvoke((Action)(()=>Inspect(this,total)));
        jobs.ContextMenuStrip!.Show(jobs,Point.Empty);
        jobs.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(b=>b.Text=="外部下载…").PerformClick();
        jobs.ContextMenuStrip.Close();
        DesktopTests.Check(inspected==2&&total==state.Jobs.Count&&state.ExternalJobs.Count==0,"preview leaves queue alone");
        Hide();
    }
}
