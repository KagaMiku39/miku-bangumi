using System.Diagnostics;
using System.Net.Http;
using System.Text;

static class Program {
    [STAThread]
    static void Main(string[] args){
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        if(args.FirstOrDefault()=="--layout-test" && args.Length==2 && Environment.GetEnvironmentVariable("MIKAN_DESK_TEST")=="1"){
            ApplicationConfiguration.Initialize();
            using var desk=new Desk(false,true);
            desk.ValidateLayout(args[1]);
            return;
        }
        using var single=new Mutex(true,@"Local\MikanDesk.Kaga.01",out bool first);
        bool login=args.Contains("--tray");
        bool silent=login||args.Contains("--background");
        if(!first){if(!silent)File.WriteAllText("show.flag","");return;}
        ApplicationConfiguration.Initialize();
        Application.AddMessageFilter(new SearchFocus());
        Application.ThreadException+=(_,e)=>{Sync.Note("界面操作失败 · "+Sync.Explain(e.Exception));MessageBox.Show("操作未完成，请查看同步记录。","米库追番");};
        try{if(Host.FirstRun(Downloader.Running))Application.Run(new Desk(silent,login:login));}catch(Exception ex){MessageBox.Show("米库追番未能启动，请检查程序、下载目录与本机配置。\n"+ex.GetType().Name);}
    }
}
partial class Desk:Form{
    const string SecretFile="personal.bin";
    readonly State state=State.Read();
    readonly DirectSpeeds speeds=new();
    readonly DirectShadow shadow=new();
    readonly Downloader client=new();
    StreamCoordinator? streams;
    StreamCoordinator Streams=>streams??=new StreamCoordinator(client,()=>Host.Root,LaunchStream,NoteStream){OnLaunch=(hash,p)=>TrackPlayer(hash,p,null)};
    readonly TextBox rss=new(){UseSystemPasswordChar=true,PlaceholderText="粘贴蜜柑的个人 RSS 链接（含 token）"};
    readonly Label status=new(){AutoEllipsis=true,ForeColor=muted,BackColor=Color.Transparent,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
    readonly Label elapsed=new(){TextAlign=ContentAlignment.MiddleRight,ForeColor=muted,BackColor=Color.Transparent};
    DateTime started;
    readonly QueueList jobs=new(){View=View.Details,FullRowSelect=true,MultiSelect=true,ShowItemToolTips=true,HideSelection=false};
    readonly NotifyIcon tray=new(){Icon=SystemIcons.Application,Text="米库追番",Visible=true};
    readonly System.Windows.Forms.Timer clock=new(){Interval=1500};
    readonly SoftButton refresh,pause;
    DateTime next=DateTime.Now,nextView=DateTime.Now;
    bool busy,updating,quit,viewChecked;
    bool Paused=>state.DownloadsPaused;
    bool Linked=>prefs.MikanEnabled&&File.Exists(SecretFile);
    Dictionary<string,Transfer> tasks=new();
    readonly Dictionary<string,Series> pending=new();
    int rendered;
    void Place(Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);Controls.Add(c);}
    void LabelAt(string text,int x,int y,int w,int h)=>Place(new Label{Text=text,ForeColor=Color.FromArgb(72,92,99)},x,y,w,h);
    SoftButton Btn(string text,int x,int y,int w,Action action,bool main=false,string icon=""){
        var b=new SoftButton{Text=text,Symbol=icon,BackColor=main?aqua:soft,ForeColor=main?Color.White:ink};
        b.Click+=(_,_)=>action();Place(b,x,y,w,35);return b;
    }
    static void Open(string file)=>Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
    void Display(){
        if(Application.OpenForms.Cast<Form>().LastOrDefault(f=>f.Modal&&f.Visible) is {} dialog){
            dialog.Activate();return;
        }
        // Enabling the taskbar entry recreates the handle. Do it while hidden.
        if(!Visible)ShowInTaskbar=true;
        if(WindowState==FormWindowState.Minimized){
            // Restore only after Show, or Windows can keep the minimized bounds.
            ShowPainted(()=>{Show();WindowState=FormWindowState.Normal;});
        }else Show();
        Activate();EnsureCalendar();nextView=DateTime.MinValue;
    }
    bool HasDownloadWork()=>DirectPlanStore.Data.Active||state.Jobs.Values.Any(j=>
        !j.Local&&!state.ExternalJobs.ContainsKey(j.Hash)&&
        (tasks.TryGetValue(j.Hash,out var t)?Own(j,t)&&t.progress<1&&t.state is not ("error" or "missingFiles"):
        prefs.Resume.Contains(j.Hash)||!viewChecked));
    bool PausedQueue=>Paused||prefs.StrictPause;
    bool HasRunningDownloads()=>state.Jobs.Values.Concat(state.DirectSwitches.Values
        .Where(change=>change.Phase!=DirectSwitchPhase.Switched).Select(change=>change.NewJob))
        .Any(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&Active(t));
    void ShutdownStreamsForExit(){
        // ShutdownAsync captures the WinForms sync context; waiting for it
        // directly on the UI thread would deadlock until the timeout and skip
        // the qB flag restoration. Run it on a worker instead.
        try{if(streams!=null)Task.Run(()=>streams.ShutdownAsync()).Wait(TimeSpan.FromSeconds(4));}catch{}
    }
    // The clock's automatic paths. The sidebar switch turns them off; the top
    // 同步 button still runs one sync by hand.
    bool AutoSyncDue=>prefs.AutoSync&&!PausedQueue&&!changingPause&&!switchRunning&&!busy&&!working&&DateTime.Now>=next;
    bool DirectSyncDue=>prefs.AutoSync&&!PausedQueue&&!changingPause&&!switchRunning&&!busy&&!working&&!directWorking;
    void UpdateDownloadControls(){
        bool strict=prefs.StrictPause||proxyConflict;
        bool canPause=HasRunningDownloads()||DirectPlanStore.Data.Active||busy||directWorking||directPlanning||baselineReads>0||
            prefs.AutoSync&&(Linked||DirectStore.All.Count>0);
        pause.Text=changingPause?(resuming?"继续中":"暂停中"):Paused?"继续全部":"全部暂停";
        pause.Symbol=Paused?"\uE768":"\uE769";
        pause.BackColor=Paused?aqua:soft;
        pause.ForeColor=Paused?Color.White:ink;
        pause.Enabled=!strict&&!changingPause&&(Paused?!working:canPause);
        pause.AccessibleName=pause.Text;
        pause.AccessibleDescription=strict?StrictHint:changingPause||Paused&&working?"正在处理任务，请稍候。":
            Paused?"恢复内置下载和计划，保留单独暂停的任务，按原开关恢复自动同步。":!canPause?"没有正在进行的下载或自动同步。":
            "暂停内置传输、下载计划和同步。外部任务请在对应客户端暂停。";
        refresh.Enabled=!strict&&!Paused&&!changingPause&&!working&&!busy&&!directWorking&&!directPlanning;
        refresh.AccessibleName=refresh.Text;
        refresh.AccessibleDescription=strict?StrictHint:Paused?PausedHint:"手动同步追番更新（F5），不受自动同步开关限制";
        syncButton.Enabled=!Paused&&!strict&&!changingPause;
        syncButton.AccessibleName="自动同步";
        syncButton.AccessibleDescription=strict?StrictHint:Paused?"已随全部暂停锁定，继续全部后恢复原设置。":"定时检查追番更新，关闭后仍可立即同步";
        if(strict||Paused){
            activityLabel.Text=strict?"严格暂停 · 见设置":pausePending?"暂停未确认 · 将重试":changingPause?pause.Text:"已全部暂停";
            counts.Text=prefs.AutoSync?"自动同步已挂起":"自动同步已关闭";
        }
    }
    void UpdateHead(){
        UpdateDownloadControls();
        rss.PlaceholderText=Linked?"已绑定，保留空白就不会更换链接":"粘贴蜜柑个人 RSS 链接";
    }
    void FitColumns()=>FitList(jobs,210,106,230);
    static void FitList(ListView list,int first,int episode,int status){
        if(list.Columns.Count!=4||list.ClientSize.Width<=0)return;
        int available=list.ClientSize.Width;
        int[] widths=[first,episode,status];
        for(int i=0;i<widths.Length;i++){
            int width=list.LogicalToDeviceUnits(widths[i]);
            if(list.Columns[i].Width!=width)list.Columns[i].Width=width;
            available-=width;
        }
        // ClientSize already excludes a visible scrollbar. The native header
        // paints unused space in the system colour even with owner-drawn rows.
        int last=Math.Max(1,available);
        if(list.Columns[3].Width!=last)list.Columns[3].Width=last;
    }
    public void ValidateLayout(string folder){
        CreateControl();_=Handle;PerformAutoScale();PerformLayout();FitColumns();
        var report=new List<string>{$"DPI={DeviceDpi} client={ClientSize}"};
        if(new ModeConfig().Choice!=Choice.Fast)throw new InvalidOperationException("default mode test");
        var c0=new ModeConfig(Choice.Auto);
        if(c0.Fast(299,false)||!c0.Fast(300,false)||c0.Fast(310,true)||(c0 with{Choice=Choice.Quiet}).Fast(900,false)||!(c0 with{Choice=Choice.Fast}).Fast(0,true))
            throw new InvalidOperationException("auto mode test");
        using(var vad=Timing.OpenModel())report.Add($"Speech model loaded: {vad.InputMetadata.Count} inputs");
        report.Add($"Mode checks passed, idle {activity.IdleSeconds}, playback {activity.Playback()}");
        foreach(var c in Controls.OfType<SoftButton>()){
            var required=TextRenderer.MeasureText(c.Text,c.Font);
            report.Add($"{c.Text} {c.Bounds} {required} fit={c.Width>=required.Width && c.Height>=required.Height && ClientRectangle.Contains(c.Bounds)}");
        }
        File.WriteAllLines(Path.Combine(folder,"layout.txt"),report);
        tray.Dispose();
    }
    public Desk(bool silent,bool test=false,bool login=false){
        testing=test;
        SuspendLayout();
        Font=new Font("Microsoft YaHei UI",10);BackColor=paper;ForeColor=ink;
        DoubleBuffered=true;Text="米库追番";FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;ClientSize=new(DesignWidth,DesignHeight);StartPosition=FormStartPosition.CenterScreen;
        Side();
        Caption(summary,"",801,570,195,27,muted,9);summary.TextAlign=ContentAlignment.MiddleRight;
        refresh=Btn("立即同步",595,18,106,()=>_=RefreshAll(),false,"\uE72C");
        pause=Btn("全部暂停",713,18,109,()=>_=ToggleDownloads(),false,"\uE769");
        var garden=Btn("资源站",830,18,87,()=>SourceBrowser(this),icon:"\uE774");
        var settings=Btn("设置",924,18,72,Settings,false,"\uE713");
        garden.AccessibleName="资源站";settings.AccessibleName="设置";
        Place(status,213,570,486,27);status.Font=small;
        Place(elapsed,710,570,80,27);elapsed.Font=small;
        string restored=(state.FromBackup,prefs.FromBackup) switch{
            (true,true)=>"任务和偏好",(true,false)=>"任务",(false,true)=>"偏好",_=>""
        };
        if(restored!=""){
            Text+=$" · 本次启动已从备份恢复{restored}";
            status.Text=state.FromBackup?$"已从备份恢复{restored} · 下载文件需另行核对":"已从备份恢复偏好";
        }else status.Text=Linked?"正在同步…":"";
        jobs.Columns.Add("番剧",225);jobs.Columns.Add("集数",62);jobs.Columns.Add("状态 / 进度与速度",230);jobs.Columns.Add("发布标题",350);
        Place(jobs,213,122,783,444);
        Tabs();BuildLibrary();BuildCalendar(DateTime.Today);CaptureLayout();CalendarView();summary.AutoEllipsis=true;
        tray.Visible=!test;
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ResumeLayout(true);
        ArrangeWindow();
        DpiChanged+=(_,_)=>BeginInvoke(FitWindow);
        jobs.HandleCreated+=(_,_)=>Glass.ScrollColors(this);
        // Fit after the native ListView finishes WM_SIZE or its old scrollbar can survive a shrink.
        jobs.ClientSizeChanged+=(_,_)=>{
            if(jobs.IsHandleCreated)jobs.BeginInvoke(()=>{if(!jobs.IsDisposed)FitColumns();});
        };
        tray.DoubleClick+=(_,_)=>Display();
        Disposed+=(_,_)=>quietUpdate?.Dispose();
        tray.ContextMenuStrip=CreateTrayMenu();
        FormClosing+=(_,e)=>{
            if(!quit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
            else{
                quit=true;
                ShutdownStreamsForExit();
                quietUpdate?.Dispose();RestoreUploadOnExit();tray.Visible=false;tray.Dispose();
            }
        };
        Shown+=(_,_)=>{if(silent)Hide();else PrepareLayout();};if(silent){ShowInTaskbar=false;WindowState=FormWindowState.Minimized;}
        VisibleChanged+=(_,_)=>{if(Visible && WindowState!=FormWindowState.Minimized){ShowInTaskbar=true;EnsureCalendar();}};
        Resize+=(_,_)=>{if(WindowState!=FormWindowState.Minimized){ShowInTaskbar=true;ArrangeWindow();}};
        pausePending=Paused;
        Covers.MikanEnabled=testing||prefs.MikanEnabled;Feed.PreferMirror=prefs.MikanEnabled&&prefs.Mirror; SetTheme(prefs.Dark);UpdateHead();Render();
        if(test)return;
        BindTransferPolicy();
        client.InvalidProxy+=()=>{if(!quit)proxyConflict=true;};
        retryLookup=Environment.TickCount64+60000;
        NetworkChangeSetup();
        client.Listed+=RememberDirectData;
        Shown+=async(_,_)=>{
            if(prefs.Floating)ShowBall(true);
            if(!silent)EnsureCalendar();
            if(!prefs.StrictPause)await ResumeAtLogin(login);
            if(prefs.StrictPause){pausePending=true;await EnforcePause();}
            if(!quit&&!IsDisposed&&StableLink&&DirectSyncDue)await SyncDirect();
        };
        FormClosed+=(_,_)=>ball?.Dispose();
        clock.Tick+=(_,_)=>{
            ShowUpdates();
            _=CheckLink();
            if(!prefs.StrictPause&&!proxyConflict)_=Adjust();
            if(busy)elapsed.Text=(DateTime.Now-started).ToString(@"mm\:ss");
            if(File.Exists("show.flag")){File.Delete("show.flag");Display();}
            if(proxyConflict&&!prefs.StrictPause){
                modeHint.Text="BT 代理无效";
                if(!working&&!busy&&!directWorking&&!directPlanning&&!switchRunning&&!updating){
                    SetStrictPause(true);
                    status.Text="内置 BT 代理无效，请在设置中核实网络与代理";
                }
            }
            if(proxyConflict&&!prefs.StrictPause)return;
            if(prefs.StrictPause){
                modeHint.Text=pausePending?"待确认暂停":"严格暂停 · 见设置";
                _=EnforcePause();return;
            }
            if(Paused)_=EnforcePause();
            if(CanCheckSources){
                if(!StableLink)retryLookup=Environment.TickCount64+60000;
                if(AutoSyncDue&&Linked)_=Run(false);
                if(DirectSyncDue)_=SyncDirect();
            }
            if(!busy&&!working&&!directWorking&&!directPlanning&&!Paused)_=AdvanceDirectPlan();
            if(!working&&!directPlanning&&!updating&&DateTime.Now>=nextView&&
                (DirectPlanStore.Data.Active||Visible||prefs.Floating||!Paused&&state.Jobs.Count>0||streams?.Any==true))_=UpdateJobs();
        };clock.Start();
    }
    async Task Run(bool change){
        if(!prefs.MikanEnabled||BlockedByPause())return;
        if(busy||working||switchRunning||submittingDetail)return;
        ResetSwitchWatch();
        int revision=pauseRevision;
        busy=true;started=DateTime.Now;elapsed.Text="00:00";rss.Enabled=false;UpdateHead();Render();
        bool retry=false;
        var fresh=new List<Job>();
        rssFailed=false;
        string stage="读取个人订阅";
        try{
            string url=change?rss.Text.Trim():Feed.Secret(SecretFile);
            if(!Feed.Personal(url)){status.Text="请粘贴蜜柑个人 RSS 地址，格式为 https://mikanani.me/RSS/MyBangumi?token=…";return;}
            if(state.Jobs.Count>0 && !Downloader.Running())await client.Connect();
            var checkUtc=DateTime.UtcNow;
            var result=await new Sync(state,client){Watching=Watching,Today=s=>BangumiInfo.Scheduled(s.Name,checkUtc,TimeZoneInfo.Local),Interrupted=()=>revision!=pauseRevision||Paused,LatestOnly=prefs.LatestOnly,Added=j=>{
                if(!change&&j.ReleaseDay is {} day&&DateOnly.FromDateTime(DateTime.Today).DayNumber-day.DayNumber is >=0 and <7)fresh.Add(j);
            }}.Run(url,t=>{
                stage=status.Text=t;
                if(state.Jobs.Count!=rendered)Render();
            },()=>{
                if(change){File.WriteAllBytes("personal.new",Feed.Lock(url));File.Move("personal.new",SecretFile,true);rss.Clear();}
                UpdateHead();
            },s=>{if(pending.TryAdd(s.Id,s))Render();},Dispatch,IsManual);
            if(prefs.Requested.RemoveWhere(key=>state.Jobs.ContainsKey(key)||
                prefs.LatestOnly.Contains(IdOf(key))&&state.Choices.ContainsKey(key))>0)prefs.Save();
            rssFailed=result.Contains("失败")||result.Contains("不足");
            Sync.Note(result);
            status.Text=result.Contains("新增")&&!result.Contains("失败")?$"{DateTime.Now:HH:mm} 已同步"+(state.Choices.Count>0?$"  ·  {state.Choices.Count} 集待选":"")+(state.Pending.Values.Any(x=>!state.Wait.ContainsKey(x.Series.Id+"-"+x.Entry.Number))?"  ·  有待处理剧集":""):result;
        }catch(Exception ex){rssFailed=true;retry=ex is not System.Net.Http.HttpRequestException{StatusCode:System.Net.HttpStatusCode.TooManyRequests};status.Text=stage+" · "+Sync.Explain(ex);Sync.Note(status.Text);}
        finally{busy=false;pending.Clear();elapsed.Text="";rss.Enabled=true;UpdateHead();next=revision!=pauseRevision?DateTime.MinValue:DateTime.Now.AddMinutes(retry||status.Text.Contains("失败")?5:20);nextView=DateTime.MinValue;Render();}
        foreach(var job in fresh)NewEpisode(job,"蜜柑");
    }
    // A failed read is not a user-imposed speed limit. Skip reconciliation
    // until we have both an authenticated list and a known profile.
    async Task<bool?> CheckFullSpeed(){
        if(Paused||applied?.Down!=0||DirectStore.All.Count==0&&!state.Jobs.Values.Any(SourceTrial.Supported))return false;
        if(!StableLink)return null;
        try{return await client.TransferReady();}
        catch(Exception){ResetSwitchWatch(lostPoll:true);return null;}
    }
    async Task UpdateJobs(){
        updating=true;bool sampled=false;bool? unrestricted=null;
        try{if(state.Jobs.Count>0 && Downloader.Running()){
            unrestricted=await CheckFullSpeed();
            tasks=(await client.List()).ToDictionary(x=>x.hash);sampled=true;
            if(!StableLink||unrestricted==null){
                unrestricted=null;InterruptNetwork();return;
            }
            if(!Paused)await AdvancePackSchedule();
            if(!state.DirectSwitches.Values.Any(s=>s.Pending())){
                if(!await SchedulePlayback()){
                    await PromoteRecent();
                    await RecoverBlockedQueue();
                }
            }else recovery.Clear();
        }else tasks.Clear();}catch{if(!Downloader.Running())tasks.Clear();}
        updating=false;
        if(streams?.Any==true){
            try{await streams.TickAsync(tasks);}catch(Exception ex)when(CleanupError(ex)){Sync.Note("边下边看刷新 · "+Sync.Explain(ex));}
        }
        RefreshJobView(sampled,unrestricted);
        if(sampled&&!busy&&!working){_=RecordManualCompletion();_=MatchFinished();_=CommitBilingual();_=FillExtras();}
        if(!busy&&!working&&!Paused)_=AdvanceUpgrades();
    }
    void RefreshJobView(bool sampled,bool? unrestricted=false,bool deferSwitch=false){
        if(sampled&&StableLink)ObserveTransfers();
        // A single failed poll must not erase slow-task history or revoke slots.
        if(sampled&&StableLink&&unrestricted.HasValue){
            Tune();
            if(!Paused&&applied?.Down==0&&unrestricted==true){
                var directJobs=state.Jobs.Values.Where(j=>SourceTrial.Supported(j)||DirectStore.All.ContainsKey(IdOf(j.Key))).ToArray();
                speeds.Observe(directJobs,tasks);
                shadow.Observe(directJobs,tasks);
                var weak=shadow.WeakForReview(DateTime.UtcNow,h=>speeds.SlowSimplified(h,prefs.SimplifiedFloor)).FirstOrDefault();
                if(weak!=null)_=AdviseWeakSource(weak.Hash);
            }else speeds.Interrupt();
        }
        else if(!Downloader.Running()||state.Jobs.Count==0){extraSlots=0;slowCredit.Clear();nextTune=0;}
        if(!sampled)speeds.Interrupt();
        if(!deferSwitch)ObserveSwitches(StableLink&&sampled&&unrestricted.HasValue,unrestricted==true);
        viewChecked=true;Render();nextView=DateTime.Now.AddSeconds(Paused&&Visible?1.5:3);
    }
    async Task AdviseWeakSource(string hash){
        try{
            var job=state.Jobs.Values.FirstOrDefault(j=>j.Hash==hash);if(job==null)return;
            if(!DirectStore.All.TryGetValue(IdOf(job.Key),out var sub))return;
            bool simple=Feed.Analyze(job.Title).score>=300;
            if(simple&&!speeds.SlowSimplified(hash,prefs.SimplifiedFloor))return;
            var result=await FetchDirect(sub,CancellationToken.None,Math.Max(0,job.Episode-1));
            if(state.Jobs.GetValueOrDefault(job.Key)!=job||state.DirectSwitches.GetValueOrDefault(job.Key)?.Pending()==true)return;
            if(Paused||speeds.Live(hash) is not double rate||simple&&rate>=prefs.SimplifiedFloor)return;
            var better=result.Rows.Where(r=>r.Episode==job.Episode&&!r.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase)&&
                (!simple||r.Score>=300||DirectSpeeds.Beats(rate,speeds.Estimate(r),r.Score/100,prefs.SimplifiedFloor))&&
                !state.Jobs.Values.Any(j=>j.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(r=>DirectUtility(r)+speeds.Bonus(r.Title)).ThenByDescending(r=>r.Score).ThenBy(r=>r.Size).FirstOrDefault();
            if(better==null){Sync.Note($"弱源复查 · {job.Title} 第 {job.Episode} 集 · 暂未找到同集更合适来源，保留原任务");return;}
            string hint=$"第 {job.Episode} 集近 30 秒 {rate:0.00} MiB/s · 备选 {better.Title}（{better.Source}）· 保留原任务";
            shadow.SetHint(hash,hint);
            Sync.Note($"弱源复查 · {job.Title} · {hint}");
        }catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or System.Text.Json.JsonException){Sync.Note("弱源复查失败 · "+Sync.Explain(ex));}
    }
    readonly record struct PaintedJob(Job Job,string Title,string State,long Rate,double Progress,int Priority,
        long Seeds,long Peers,bool Editable,bool External,bool Night,double? Mean,Color Ink);
    readonly Dictionary<string,PaintedJob> paintedJobs=new();
    void Render(){
        if(library)UpdateShelf();
        Stats();
        if(home||library){rendered=state.Jobs.Count;return;}
        var selected=jobPicked.Concat(jobs.SelectedItems.Cast<ListViewItem>().Select(i=>i.Name)).ToHashSet();
        var focus=jobs.FocusedItem?.Name;
        
        int top=jobs.TopItem?.Index??0;
        if(paintedJobs.Count>state.Jobs.Count+64)paintedJobs.Clear();
        var wanted=new List<ListViewItem>(state.Jobs.Count);
        var current=jobs.Items;
        rendered=state.Jobs.Count;
        if(busy && rendered==0 && pending.Count==0)
            wanted.Add(new ListViewItem(new[]{"个人订阅","—","读取中","正在查询往期剧集…"}){Name="loading"});
        foreach(var s in pending.Values.Where(s=>!state.Jobs.Values.Any(j=>j.Name==s.Name)))
            wanted.Add(new ListViewItem(new[]{s.Name,"—","核对中","正在核对版本…"}){Name="pending-"+s.Id});
        int Rank(Job j) => j.Local ? 1 : tasks.TryGetValue(j.Hash,out var t) ?
            t.progress>=1 ? 1 : t.state is "downloading" or "forcedDL" ? 0 : t.state=="queuedDL" ? 3 : 2 : 4;
        var movable=Movable(tasks);
        bool offline=tasks.Count==0&&viewChecked&&state.Jobs.Count>0&&!Downloader.Running();
        foreach(var j in state.Jobs.Values.Where(Match).OrderBy(j=>ExtraOrder(j.ExtraLabel)).ThenBy(j=>movable.Contains(j.Hash)?-1:Rank(j))
            .ThenBy(j=>movable.Contains(j.Hash)?DisplayPriority(j.Hash):0).ThenBy(j=>j.Name).ThenBy(j=>j.Episode)){
            string shownName=YucFeed.Name(IdOf(j.Key),DisplaySeries(j));
            if(j.Origin==JobOrigin.Bilingual)shownName+=" · 双语升级";
            if(state.DirectSwitches.GetValueOrDefault(j.Key) is {} trial&&trial.Pending())
                shownName+=" · 比速中";
            var snapshot=tasks.GetValueOrDefault(j.Hash);
            bool mismatch=!j.Local&&snapshot!=null&&!Same(j.Folder,snapshot.save_path);
            var meanRate=snapshot!=null&&DisplayRate(snapshot)>0?speeds.Live(j.Hash):null;
            // The streaming phase is part of the paint stamp: without it a label
            // change (正在缓冲/可播放/等待数据) would keep the cached row text.
            var streamLabel=!j.Local&&snapshot!=null&&snapshot.progress<1&&streams?.Has(j.Hash)==true?streams.Label(j.Hash):null;
            if(Paused&&!pausePending&&!changingPause&&!j.Local&&snapshot!=null&&Own(j,snapshot)&&(Active(snapshot)||Stopped(snapshot)&&prefs.Resume.Contains(j.Hash)))
                streamLabel="全部暂停 · "+snapshot.progress.ToString("P1");
            string guidance=offline&&!busy&&!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash)
                ?"下载器未启动，进度待核对。全局暂停设置独立生效，请勿重复添加。":"";

            if(!j.Local&&snapshot!=null&&Own(j,snapshot)){
                if(snapshot.state=="missingFiles"){
                    streamLabel=snapshot.progress>=1?"文件缺失 · 原 100%":"文件缺失 · 核对路径";
                    guidance="缺失不计完成。请检查磁盘，移回原路径后校验，勿删除、覆盖或重下。";
                }else if(Stopped(snapshot)&&snapshot.progress==0&&!PackHoldStore.Held.Contains(j.Hash)){
                    streamLabel=(Paused&&!pausePending&&!changingPause&&prefs.Resume.Contains(j.Hash)?"全部暂停":"暂停")+" 0% · 核对文件";
                    guidance="开始可能重下。若曾移动文件，请移回原路径后在下载器校验，勿覆盖。";
                }
            }
            var stamp=new PaintedJob(j,shownName,mismatch?"different-folder":streamLabel??snapshot?.state??(busy||!viewChecked?"waiting":offline?"offline":"missing"),
                snapshot==null?0:DisplayRate(snapshot),snapshot?.progress??0,movable.Contains(j.Hash)?DisplayPriority(j.Hash):0,snapshot?.num_seeds??0,snapshot?.num_leechs??0,
                movable.Contains(j.Hash),state.ExternalJobs.ContainsKey(j.Hash),Night,meanRate,ForeColor);
            bool sameIndex=wanted.Count<current.Count&&current[wanted.Count].Name==j.Hash;
            if(sameIndex&&paintedJobs.TryGetValue(j.Hash,out var previous)&&previous==stamp){
                wanted.Add(current[wanted.Count]);continue;
            }
            paintedJobs[j.Hash]=stamp;
            string msg=j.Local?"已完成":offline?"下载器未启动":"未连接或已移除";
            if(!j.Local&&tasks.TryGetValue(j.Hash,out var t)){
                var bytes=DisplayRate(t);
                var rate=bytes==0?"等待数据":bytes>=1048576?$"{bytes/1048576d:0.0} MiB/s":$"{bytes/1024d:0.#} KiB/s";
                msg=t.state switch{
                "metaDL" or "forcedMetaDL"=>"读取磁链 · "+t.num_seeds+" 做种",
                    _=>TransferLabel(t) is "" or "下载中"?$"{t.progress:P1} · {rate}":TransferLabel(t)};
                if(msg=="已暂停")msg=PackHoldStore.Held.Contains(j.Hash)?"等待前一组":"单独暂停";
            }else if(busy || !viewChecked)msg="获取状态中";
            if(mismatch)msg="目录不符 · 未接管";
            if(!j.Local&&state.ExternalJobs.ContainsKey(j.Hash))msg=tasks.GetValueOrDefault(j.Hash) is {progress:>0} ext?$"备份 {ext.progress:P1} · 外部":"已交给扩展";
            if(streamLabel!=null&&!state.ExternalJobs.ContainsKey(j.Hash))msg=streamLabel;
            if(movable.Contains(j.Hash))msg=$"↕ {DisplayPriority(j.Hash)} · {msg}";
            string number=EpisodeNumber(j);
            if(j.MainVideo!=null&&snapshot?.progress<1)msg="补充 · "+msg;
            var item=sameIndex?current[wanted.Count]:new ListViewItem(new[]{shownName,number,msg,j.Title}){Tag=j,Name=j.Hash};
            item.ToolTipText=guidance;
            if(sameIndex){
                if(item.Text!=shownName)item.Text=shownName;
                if(item.SubItems[1].Text!=number)item.SubItems[1].Text=number;
                if(item.SubItems[2].Text!=msg)item.SubItems[2].Text=msg;
                if(item.SubItems[3].Text!=j.Title)item.SubItems[3].Text=j.Title;
                item.Tag=j;
            }
            var color=Rank(j)==0?accent:ForeColor;
            if(item.ForeColor!=color)item.ForeColor=color;
            wanted.Add(item);
        }
        visibleJobCount=wanted.Count(x=>x.Tag is Job);
        // Keep the native rows, scroll offset and selection when a queue poll changes ranks.
        bool resized=wanted.Count!=jobs.Items.Count,changed=resized;
        batchingSelection=true;
        if(resized)jobs.BeginUpdate();
        try{
            while(jobs.Items.Count>wanted.Count)jobs.Items.RemoveAt(jobs.Items.Count-1);
            for(int i=0;i<wanted.Count;i++){
                var nextRow=wanted[i];
                bool append=i==jobs.Items.Count;
                if(append)jobs.Items.Add(nextRow);
                var row=jobs.Items[i];
                if(!append&&ReferenceEquals(row,nextRow))continue;
                bool different=append||row.Name!=nextRow.Name;
                changed|=different;
                if(different)row.Name=nextRow.Name;
                for(int col=0;col<nextRow.SubItems.Count;col++){
                    var value=nextRow.SubItems[col].Text;
                    if(row.SubItems[col].Text!=value)row.SubItems[col].Text=value;
                }
                row.ToolTipText=nextRow.ToolTipText;
                row.Tag=nextRow.Tag;
                if(row.ForeColor!=nextRow.ForeColor)row.ForeColor=nextRow.ForeColor;
                if(different){
                    row.Selected=selected.Contains(row.Name);
                    row.Focused=row.Name==focus;
                }
            }
            if(changed){
                jobPicked.Clear();jobPicked.UnionWith(wanted.Where(i=>selected.Contains(i.Name)).Select(i=>i.Name));
            }
        }finally{
            if(resized)jobs.EndUpdate();
            batchingSelection=false;
        }
        if(resized){
            FitColumns();
            if(top>0&&jobs.Items.Count>top)jobs.TopItem=jobs.Items[top];
        }
        UpdateSelection();
    }
}
