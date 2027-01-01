using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

// REQ-042: desk-level streaming wiring against a fake qB Web API. Real sockets
// are the loopback range server; the player is only PreviewPlayback, so no
// PotPlayer/VLC window, user data or real download is touched.
sealed class StreamingDeskQb : HttpMessageHandler {
    internal string Hash="",Folder="",Name="video.mkv";
    internal int PieceSize=256<<10;internal long FileSize=8<<20;internal int Pieces=32;
    internal int[] States=Fixtures.States(32,0,1,2,3);
    internal string State="downloading";internal double Progress=0;
    internal bool Seq,First,Present=true,AcceptAdd;
    internal int ToggleSeq,ToggleFirst,Adds,Starts,Stops;
    internal Transfer Row()=>new(Hash,"测试",State,Progress,0,Path.Combine(Folder,Name),Folder,FileSize,seq_dl:Seq,f_l_piece_prio:First);
    static HttpResponseMessage Text(string s)=>new(HttpStatusCode.OK){Content=new StringContent(s,Encoding.UTF8,"text/plain")};
    static HttpResponseMessage Json(string s)=>new(HttpStatusCode.OK){Content=new StringContent(s,Encoding.UTF8,"application/json")};
    static HttpResponseMessage Fail(HttpStatusCode c)=>new(c){Content=new StringContent("err",Encoding.UTF8,"text/plain")};
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return Text("5.3.1");
        if(path=="/auth/login")return Text("Ok.");
        if(path=="/torrents/info")return Json(Present?JsonSerializer.Serialize(new[]{Row()}):"[]");
        if(path=="/torrents/files")return Present?Json(JsonSerializer.Serialize(new[]{new TorrentFile(0,Name,FileSize,Progress,1)})):Fail(HttpStatusCode.NotFound);
        if(path=="/torrents/properties")return Present?Json(JsonSerializer.Serialize(new TorrentProperties(PieceSize,FileSize,Pieces))):Fail(HttpStatusCode.NotFound);
        if(path=="/torrents/pieceStates")return Present?Json(JsonSerializer.Serialize(States)):Fail(HttpStatusCode.NotFound);
        if(path is "/torrents/toggleSequentialDownload" or "/torrents/toggleFirstLastPiecePrio"){
            await request.Content!.ReadAsStringAsync(ct);
            if(path.EndsWith("toggleSequentialDownload",StringComparison.Ordinal)){Seq=!Seq;ToggleSeq++;}else{First=!First;ToggleFirst++;}
            return Text("Ok.");
        }
        if(path=="/torrents/add"){
            Adds++;
            if(AcceptAdd){Present=true;return Text("Ok.");}
            return Text("Fails.");
        }
        if(path=="/torrents/start"){Starts++;return Text("Ok.");}
        if(path=="/torrents/stop"){Stops++;return Text("Ok.");}
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

partial class Desk {
    static void StreamPump(Task task){
        var watch=Stopwatch.StartNew();
        while(!task.IsCompleted){Application.DoEvents();if(watch.ElapsedMilliseconds>10000)throw new TimeoutException();Thread.Sleep(1);}
        task.GetAwaiter().GetResult();
    }
    internal static void ExerciseStreamingDesk(){
        string name="边看测试";
        string folder=Path.Combine(Host.Root,Feed.FolderName(name));
        Directory.CreateDirectory(folder);
        string hash=new string('e',40);
        string key="960300000-1";
        byte[] data=Fixtures.Mkv(8<<20,256<<10,false);
        File.WriteAllBytes(Path.Combine(folder,"video.mkv.!qB"),data);
        var qb=new StreamingDeskQb{Hash=hash,Folder=folder};
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        desk.clock.Stop(); // this exercise drives Play/Tick/Act directly; no timer races
        try{
            desk.state.Jobs.Clear();desk.state.ExternalJobs.Clear();desk.state.DownloadsPaused=false;desk.prefs.Resume.Clear();
            desk.state.Jobs[key]=new Job(key,name,1,"测试发布",hash,folder);
            desk.tasks=new(){[hash]=qb.Row()};
            string played="";
            desk.PreviewPlayback=url=>played=url;
            desk.Switch(false);
            var start=desk.Play(hash);StreamPump(start);
            DesktopTests.Check(start.GetAwaiter().GetResult()&&desk.status.Text.Contains("边下边看"),
                "REQ-042 Enter on an unfinished task enters 边下边看 and reports it");
            DesktopTests.Check(qb.Seq&&qb.First&&qb.ToggleSeq==1&&qb.ToggleFirst==1&&qb.Starts==0&&qb.Stops==0&&qb.Adds==0,
                "REQ-042 desk entry toggles only the two download flags and never starts/stops/adds");
            desk.Render();
            var row=desk.jobs.Items.Cast<ListViewItem>().Single(i=>i.Name==hash);
            DesktopTests.Check(row.SubItems[2].Text=="正在缓冲","REQ-042 download list shows 正在缓冲 while the start window is missing");
            qb.States=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
            desk.tasks=new(){[hash]=qb.Row()};
            StreamPump(desk.Streams.TickAsync(desk.tasks));
            DesktopTests.Check(played.StartsWith("http://127.0.0.1:")&&played.EndsWith("/video.mkv")&&played.Contains(hash),
                "REQ-042 the ready task auto-launches the loopback URL through the player preview");
            desk.Render();
            row=desk.jobs.Items.Cast<ListViewItem>().Single(i=>i.Name==hash);
            DesktopTests.Check(row.SubItems[2].Text=="可播放","REQ-042 download list shows 可播放 once the start window is verified");
            row.Selected=true;
            var menu=desk.jobs.ContextMenuStrip!;
            menu.Show(desk.jobs,Point.Empty);
            DesktopTests.Check(menu.Items.Cast<ToolStripItem>().Any(i=>i.Available&&i.Text=="停止边看（恢复普通下载）"&&i.ToolTipText!.Contains("不关闭播放器")),"REQ-085 active stream stop explains player ownership");
            menu.Close();
            var leave=desk.Act("leave");StreamPump(leave);
            DesktopTests.Check(!desk.Streams.Has(hash)&&!qb.Seq&&!qb.First&&qb.ToggleSeq==2&&qb.ToggleFirst==2,
                "REQ-042 停止边看 closes the session and restores the flags it changed");
            DesktopTests.Check(desk.status.Text.Contains("已停止边看"),"REQ-042 停止边看 is reported in the status line");
            // Global pause must not be bypassed by streaming.
            desk.state.DownloadsPaused=true;
            qb.States=Fixtures.States(32,0,1,2,3);
            int toggles=qb.ToggleSeq+qb.ToggleFirst;
            var paused=desk.Play(hash);StreamPump(paused);
            DesktopTests.Check(!paused.GetAwaiter().GetResult()&&desk.status.Text.Contains("继续全部")&&toggles==qb.ToggleSeq+qb.ToggleFirst&&!desk.Streams.Has(hash),
                "REQ-042 global pause refuses streaming without changing any flag");
            desk.state.DownloadsPaused=false;
            // External tasks keep normal download/completed playback.
            desk.state.ExternalJobs[hash]="X";
            var external=desk.Play(hash);StreamPump(external);
            DesktopTests.Check(!external.GetAwaiter().GetResult()&&desk.status.Text.Contains("不支持边下边看"),"REQ-042 external tasks are not streamed");
            desk.state.ExternalJobs.Clear();
            // Unsupported container falls back before touching qB flags.
            File.WriteAllBytes(Path.Combine(folder,"video.mkv.!qB"),Fixtures.Pattern(8<<20));
            qb.States=Fixtures.States(32,0,1,2,3);
            toggles=qb.ToggleSeq+qb.ToggleFirst;
            var bad=desk.Play(hash);StreamPump(bad);
            DesktopTests.Check(!bad.GetAwaiter().GetResult()&&desk.status.Text.Contains("继续下载")&&toggles==qb.ToggleSeq+qb.ToggleFirst&&!qb.Seq&&!qb.First,
                "REQ-042 unsupported container keeps normal download and leaves qB flags alone");
            // Extra clips, bilingual candidates and pending source upgrades keep normal download.
            var baseJob=desk.state.Jobs[key];
            desk.state.Jobs[key]=baseJob with{Origin=JobOrigin.Supplement,ExtraLabel="OP1"};
            var extra=desk.Play(hash);StreamPump(extra);
            DesktopTests.Check(!extra.GetAwaiter().GetResult()&&desk.status.Text.Contains("不支持边下边看")&&!desk.Streams.Has(hash),
                "REQ-042 supplement OP/ED task does not enter streaming");
            desk.state.Jobs[key]=baseJob with{Origin=JobOrigin.Bilingual};
            var bilingual=desk.Play(hash);StreamPump(bilingual);
            DesktopTests.Check(!bilingual.GetAwaiter().GetResult()&&desk.status.Text.Contains("不支持边下边看"),
                "REQ-042 bilingual candidate does not enter streaming");
            desk.state.Jobs[key]=baseJob;
            desk.state.Replaced[key]=baseJob;
            var upgrade=desk.Play(hash);StreamPump(upgrade);
            DesktopTests.Check(!upgrade.GetAwaiter().GetResult()&&desk.status.Text.Contains("不支持边下边看")&&toggles==qb.ToggleSeq+qb.ToggleFirst&&!qb.Seq&&!qb.First,
                "REQ-042 pending source-upgrade replacement does not enter streaming");
            desk.state.Replaced.Remove(key);
            // System default is a shell HTTP handler (normally a browser), not a reliable media player.
            string previousPlayer=desk.prefs.Player;
            desk.prefs.Player="System";
            var system=desk.Play(hash);StreamPump(system);
            DesktopTests.Check(!system.GetAwaiter().GetResult()&&desk.status.Text.Contains("不能可靠播放")&&!Host.CanStream("System")&&!desk.Streams.Has(hash),
                "REQ-042 系统默认播放器 does not enter streaming and keeps normal download");
            desk.prefs.Player=previousPlayer;
            // Host.PlayStream passes the URL rather than a library path and attaches existing subtitles.
            ProcessStartInfo? psi=null;
            string sub=Path.Combine(folder,"video.chs.ass");
            Host.PlayStream("http://127.0.0.1:12345/miku/token/x/video.mkv","PotPlayer",new[]{sub},p=>{psi=p;return null;});
            bool handed=psi!=null&&(psi.UseShellExecute?psi.FileName=="http://127.0.0.1:12345/miku/token/x/video.mkv":
                psi.ArgumentList.Count>=1&&psi.ArgumentList[0]=="http://127.0.0.1:12345/miku/token/x/video.mkv"&&
                psi.ArgumentList.Any(a=>a.EndsWith("video.chs.ass")&&(a.StartsWith("/sub=")||a.StartsWith("--sub-file="))));
            DesktopTests.Check(handed,"REQ-042 Host.PlayStream hands over the stream URL and attaches an existing subtitle path");
            // Normal exit from the UI must restore flags without deadlocking on the sync context.
            File.WriteAllBytes(Path.Combine(folder,"video.mkv.!qB"),Fixtures.Mkv(8<<20,256<<10,false));
            qb.States=Fixtures.States(32,0,1,2,3);qb.State="downloading";qb.Progress=0;
            desk.prefs.Player=previousPlayer;desk.state.ExternalJobs.Clear();desk.state.Replaced.Clear();desk.state.Jobs[key]=baseJob;
            desk.tasks[hash]=qb.Row();
            var ep=desk.Episodes().Single(e=>e.Key==key);
            void Capture(Form f,string name){
                if(Environment.GetEnvironmentVariable("MIKU_PICKER_SHOTS") is not {} dir)return;
                using var image=new Bitmap(f.Width,f.Height);
                f.DrawToBitmap(image,f.ClientRectangle);
                image.Save(Path.Combine(dir,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            var other=baseJob with{Key="960300001-2",Hash=new string('a',40),Name="星空旅行",Episode=2};
            desk.state.Jobs[other.Key]=other;
            desk.tasks[other.Hash]=qb.Row() with{hash=other.Hash,state="stoppedDL",progress=0.42};
            var second=desk.Episodes().Single(e=>e.Key==other.Key);
            var siblings=Enumerable.Range(2,5).Select(n=>{
                var j=baseJob with{Key="960300000-"+n,Hash=n.ToString("x40"),Episode=n};
                desk.state.Jobs[j.Key]=j;
                if(n!=5)desk.tasks[j.Hash]=qb.Row() with{hash=j.Hash,state=n==3?"pausedDL":"downloading",progress=n==2?1:0.38};
                if(n==4)desk.state.ExternalJobs[j.Hash]="fixture";
                if(n==6)desk.state.Replaced[j.Key]=j;
                return desk.Episodes().Single(e=>e.Key==j.Key);
            }).ToArray();
            qb.State="stoppedDL";
            var stale=desk.Play(hash);StreamPump(stale);
            DesktopTests.Check(!stale.Result&&!qb.Seq&&!qb.First,"REQ-060 live pause beats a stale downloading row");
            qb.State="downloading";
            int launches=0;
            desk.PreviewPlayback=url=>{played=url;launches++;};
            bool enabled=false;
            int before=qb.ToggleSeq;
            desk.BeginInvoke((Action)(()=>{
                var f=desk.OwnedForms.Single(d=>d.Text=="选集播放");
                var buttons=f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().ToArray();
                var b=buttons[0];
                DesktopTests.Check(buttons.Select(x=>x.EpisodeStatus).SequenceEqual(["边下边看","可播放","已暂停","外部任务","待载入","换源中"]),"REQ-060 grid distinguishes eligibility and explains unavailable episodes");
                foreach(var item in buttons.Skip(2)){
                    item.Focus();
                    var enter=typeof(SoftButton).GetMethod("ProcessDialogKey",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
                    DesktopTests.Check(enter.Invoke(item,[Keys.Enter]) is true&&f.Visible,"REQ-060 Enter handled by "+item.EpisodeStatus);
                    DesktopTests.Check(item.Focused&&buttons.Single(x=>x.ShowingDetails)==item&&f.Controls.OfType<Label>().Any(l=>l.Text==item.AccessibleDescription),"REQ-060 focus and recovery hint for "+item.EpisodeStatus);
                }
                buttons[2].Focus();buttons[2].PerformClick();Capture(f,"paused");
                b.Focus();
                enabled=b.Enabled;
                desk.CheckSharedHash(ep,b);b.PerformClick();
                DesktopTests.Check(qb.ToggleSeq==before+1&&launches==0,"REQ-060 repeat click reuses one session without early launch");
                Capture(f,"grid");
                desk.CheckPickerRefresh(qb,buttons,ep,siblings[0]);
                launches=0;
                f.Close();
            }));
            desk.Playback([ep,..siblings]);
            DesktopTests.Check(enabled&&desk.Streams.Has(hash),"REQ-060 downloading episode starts from the grid");
            desk.BeginInvoke((Action)(()=>{
                var f=desk.OwnedForms.Single(d=>d.Text=="选集播放");
                var b=f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().Single();
                DesktopTests.Check(b.EpisodeStatus=="正在缓冲","REQ-060 reopen retains buffering state");
                qb.Progress=1;qb.State="uploading";
                qb.States=Fixtures.States(32,Enumerable.Range(0,32).ToArray());
                File.Move(Path.Combine(folder,"video.mkv.!qB"),Path.Combine(folder,"video.mkv"));
                desk.tasks[hash]=qb.Row();
                StreamPump(desk.Streams.TickAsync(desk.tasks));
                StreamPump(Task.Delay(1200));
                DesktopTests.Check(b.EpisodeStatus=="可播放"&&launches==1&&played.StartsWith("http://127.0.0.1:")&&!qb.Seq&&!qb.First,"REQ-060 completion during buffering refreshes in place and launches once");
                f.Close();
            }));
            desk.Playback([ep]);
            StreamPump(desk.Streams.Leave(hash,"已停止边看"));
            File.Move(Path.Combine(folder,"video.mkv"),Path.Combine(folder,"video.mkv.!qB"));
            qb.Progress=0;qb.State="downloading";qb.States=Fixtures.States(32,0,1,2,3);
            desk.tasks[hash]=qb.Row();
            desk.BeginInvoke((Action)(()=>{
                var f=desk.OwnedForms.Single(d=>d.Text=="播放");
                var list=f.Controls.OfType<ListView>().Single();
                var play=f.Controls.OfType<SoftButton>().Single(b=>b.Text=="播放所选");
                list.Items[1].Selected=true;play.PerformClick();
                DesktopTests.Check(f.Visible&&!desk.Streams.Has(other.Hash)&&f.Controls.OfType<Label>().Any(l=>l.Text.Contains("继续该任务")),"REQ-060 paused row stays open with recovery hint");
                list.Items[0].Selected=true;
                Capture(f,"list");
                play.PerformClick();
                if(f.DialogResult!=DialogResult.OK)f.Close();
            }));
            desk.SelectEpisodes(true,false,[ep.Id,second.Id],[ep,second]);
            DesktopTests.Check(desk.Streams.Has(hash)&&qb.Adds==0&&qb.Starts==0&&qb.Stops==0,"REQ-060 multiple shows stream the same task without changing pause intent");
            desk.BeginInvoke((Action)(()=>{
                var f=desk.OwnedForms.Single(d=>d.Text=="选集播放");
                var buttons=f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().ToArray();
                buttons[0].Focus();
                desk.tasks[hash]=qb.Row() with{state="error"};
                StreamPump(desk.Streams.TickAsync(desk.tasks));
                StreamPump(Task.Delay(1200));
                bool Reason()=>f.Controls.OfType<Label>().Any(l=>l.Text.Contains("已停止边看")&&l.Text.Contains("检查"));
                DesktopTests.Check(Reason(),"REQ-060 live failure preserves stream exit and action");
                buttons[1].Focus();buttons[0].Focus();
                DesktopTests.Check(Reason(),"REQ-060 returning to failed episode restores its own reason");
                f.Close();
            }));
            desk.Playback([ep,..siblings]);
            desk.tasks[hash]=qb.Row();
            desk.tasks[hash]=qb.Row() with{progress=1,state="missingFiles"};
            DesktopTests.Check(!desk.EpisodeOption(ep,true).Allowed,"REQ-060 missing files override stale completion");
            desk.tasks[hash]=qb.Row();
            var arm=desk.Play(hash,other);StreamPump(arm);
            DesktopTests.Check(arm.GetAwaiter().GetResult()&&qb.Seq&&qb.First&&desk.Streams.Has(hash),"REQ-042 session armed before the exit test");
            var exitWatch=Stopwatch.StartNew();
            // DoEvents above uninstalls WindowsFormsSynchronizationContext; install
            // it explicitly so the blocking Wait really faces the UI context.
            var previousContext=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try{desk.ShutdownStreamsForExit();}
            finally{SynchronizationContext.SetSynchronizationContext(previousContext);}
            exitWatch.Stop();
            DesktopTests.Check(!qb.Seq&&!qb.First,"REQ-042 FormClosing restores the streaming flags on the real UI path");
            DesktopTests.Check(exitWatch.ElapsedMilliseconds<3000,"REQ-042 FormClosing does not block on the sync-context timeout");
            DesktopTests.Check(!desk.Streams.Has(hash),"REQ-042 exit shutdown closes the streaming session");
        }finally{if(!desk.IsDisposed)desk.Hide();}
    }
}
