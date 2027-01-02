using System.Net.Http;

partial class Desk {
    // Other desktop suites dispose the thread's shared WinForms marshaling
    // window. Post delayed fake HTTP replies to this fixture's live form.
    sealed class PauseContext(Control owner):SynchronizationContext {
        public override void Post(SendOrPostCallback callback,object? value)=>owner.BeginInvoke(()=>callback(value));
    }
    internal static void ExercisePauseConsistency(){
        var poll=new PlanPoll{Queue=[],SessionApi=true};
        using var http=new HttpClient(poll){BaseAddress=new Uri("http://fake.invalid/")};
        using var d=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        void Await(Task task){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(!task.IsCompleted){Application.DoEvents();if(watch.ElapsedMilliseconds>15000)throw new TimeoutException();Thread.Sleep(1);}
            task.GetAwaiter().GetResult();
        }
        d.BindTransferPolicy();d.ShowInTaskbar=false;d.Opacity=0;d.Show();
        var previous=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new PauseContext(d));
        try{
            DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
            d.state.Jobs.Clear();d.state.Blocked.Clear();d.state.DownloadsPaused=false;
            d.prefs.Resume.Clear();d.prefs.AutoSync=d.syncButton.Checked=true;
            d.prefs.StrictPause=d.prefs.MikanEnabled=false;
            string name="暂停一致性";
            foreach(string phase in new[]{"downloading","queuedDL","stoppedDL","error","missingFiles"}){
                int ep=d.state.Jobs.Count+1;
                string key="860300000-"+ep;
                var j=d.state.Jobs[key]=new Job(key,name,ep,"测试",(860300000+ep).ToString("x40"),Path.Combine(Host.Root,Feed.FolderName(name)));
                poll.Queue.Add(new Transfer(j.Hash,j.Name,phase,.2,1048576,"",j.Folder,100));
            }
            var original=poll.Queue.ToArray();
            d.tasks=poll.Queue.ToDictionary(t=>t.hash);d.Switch(false);d.Render();
            void Pick(string hash){
                d.jobPicked.Clear();d.jobPicked.Add(hash);d.ApplyJobSelection();
            }
            DesktopTests.Check(d.speed.Text=="1.00 MiB/s","only live transfers contribute despite stale stopped, queued and failed rates");
            d.WindowState=FormWindowState.Normal;
            d.ClientSize=new(d.LogicalToDeviceUnits(MinWidth),d.LogicalToDeviceUnits(MinHeight));
            d.ArrangeWindow();d.Render();Application.DoEvents();
            Pick(original[0].hash);
            foreach(bool dark in new[]{true,false}){
                d.SetTheme(dark);
                var row=d.jobs.Items.Cast<ListViewItem>().Single(i=>i.Name==original[0].hash);
                DesktopTests.Check(d.jobs.Visible&&d.ClientSize.Width>=d.LogicalToDeviceUnits(MinWidth)&&row.Selected&&row.SubItems[2].Text.Contains("MiB/s")&&
                    d.jobs.Columns[2].Width>=d.LogicalToDeviceUnits(220)&&!d.jobs.GridLines,"minimum queue retains selected progress and speed without grid");
                using var shot=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(shot,new Rectangle(Point.Empty,d.Size));
                shot.Save(dark?"download-dark.png":"download-light.png",System.Drawing.Imaging.ImageFormat.Png);
                var origin=d.jobs.PointToScreen(Point.Empty)-new Size(d.Bounds.Location);
                int y=origin.Y+d.jobs.ClientSize.Height-d.LogicalToDeviceUnits(12);
                DesktopTests.Check(Enumerable.Range(origin.X+4,d.jobs.ClientSize.Width-8).All(x=>shot.GetPixel(x,y)==shot.GetPixel(origin.X+4,y)),
                    "empty list area has no column dividers");
            }
            var failed=original[3];
            Pick(original[4].hash);
            DesktopTests.Check(!d.jobActions[1].Enabled,"missing files cannot be retried");
            Pick(failed.hash);
            DesktopTests.Check(d.jobActions[1].Enabled&&d.jobActions[1].Text=="重试"&&!Stopped(failed),"owned error can retry without becoming stopped");
            foreach(bool dark in new[]{false,true}){
                d.SetTheme(dark);d.ArrangeWindow();d.Render();Application.DoEvents();
                using var shot=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(shot,new Rectangle(Point.Empty,d.Size));
                shot.Save($"retry-{dark}.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            poll.WaitList=new(TaskCreationOptions.RunContinuationsAsynchronously);
            var interrupted=d.StartSelectedDownloads();
            d.state.DownloadsPaused=true;poll.WaitList.SetResult();Await(interrupted);
            DesktopTests.Check(d.status.Text==PausedHint&&poll.StartCalls==0,"pause during list replaces pending retry feedback");
            d.state.DownloadsPaused=false;poll.WaitList=null;d.Render();Pick(failed.hash);
            poll.IgnoreStart=true;
            var confirming=d.StartSelectedDownloads();
            DesktopTests.Check(poll.StartCalls==1&&!confirming.IsCompleted,"retry submitted before pause");
            d.state.DownloadsPaused=true;Await(confirming);
            DesktopTests.Check(d.status.Text==PausedHint&&poll.StartCalls==1,"pause during retry confirmation keeps pause feedback");
            d.state.DownloadsPaused=false;poll.StartCalls=0;d.Render();Pick(failed.hash);
            var pendingRetry=d.StartSelectedDownloads();
            DesktopTests.Check(!d.jobActions[1].Enabled,"retry disables immediately while awaiting readback");
            Await(pendingRetry);
            DesktopTests.Check(d.jobActions[1].Enabled&&poll.StartCalls==1&&d.status.Text.Contains("未确认")&&original.SequenceEqual(poll.Queue),"HTTP success alone cannot confirm retry");
            poll.IgnoreStart=false;
            poll.Queue[3]=failed with{save_path=Host.Root};
            Await(d.StartSelectedDownloads());
            DesktopTests.Check(poll.StartCalls==1,"changed ownership refuses stale retry");
            poll.Queue[3]=failed;d.tasks[failed.hash]=failed;d.Render();Pick(failed.hash);
            d.directWorking=true;
            var retry=d.StartSelectedDownloads();
            DesktopTests.Check(!retry.IsCompleted&&!d.jobActions[1].Enabled,"retry waits for background work and prevents duplicate clicks");
            Await(d.StartSelectedDownloads());d.directWorking=false;Await(retry);Await(d.StartSelectedDownloads());
            DesktopTests.Check(poll.StartCalls==2&&poll.Queue[3]==(failed with{state="downloading"})&&
                poll.Queue.Where(t=>t.hash!=failed.hash).SequenceEqual(original.Where(t=>t.hash!=failed.hash))&&poll.Submitted.Count==0,
                "retry starts only the original hash once and preserves progress");
            poll.Queue[3]=failed;d.tasks[failed.hash]=failed;d.Render();d.SelectJobs(true);
            DesktopTests.Check(d.jobActions[1].Text=="开始","multi-selection retains normal start");
            poll.WaitSession=new(TaskCreationOptions.RunContinuationsAsynchronously);
            var first=d.ToggleDownloads();
            Await(d.ToggleDownloads());
            DesktopTests.Check(!first.IsCompleted&&d.Paused&&!d.pause.Enabled&&!d.DirectSyncDue&&!d.AutoSyncDue,"pause gates timers immediately and rejects double click");
            d.Switch(true);poll.WaitSession.SetResult();Await(first);d.Switch(false);
            DesktopTests.Check(poll.SessionPaused&&poll.SessionPosts==1&&poll.SessionReads==1&&d.prefs.Resume.Count==0&&State.Read().DownloadsPaused,"session paused and read back across page change");
            DesktopTests.Check(d.pause.Enabled&&d.pause.Text=="继续全部"&&!d.refresh.Enabled&&!d.syncButton.Enabled&&d.syncButton.Checked,"empty restore set still offers continue and locks switches");
            DesktopTests.Check(d.speed.Text=="—"&&d.jobs.Items[original[0].hash]!.SubItems[2].Text.Contains("全部暂停"),"session pause masks retained speed and active state");
            bool blocked=false;
            try{Await(d.client.AddMagnet("unused",Host.Root,new string('a',40),false));}
            catch(OperationCanceledException){blocked=true;}
            DesktopTests.Check(blocked&&poll.Submitted.Count==0,"bound downloader gate refuses an add before sending HTTP");
            Pick(failed.hash);Await(d.StartSelectedDownloads());
            DesktopTests.Check(!d.jobActions[1].Enabled&&poll.StartCalls==2,"global pause blocks single retry");
            d.SelectJobs(true);Await(d.SetSelectedPaused(true));Await(d.Act("resume"));Await(d.Act("stop"));
            d.AddDownloadDialog();
            Await(d.StartDirectPlan([],"waves",false,[],new()));
            var msg=new Message();d.ProcessCmdKey(ref msg,Keys.F5);
            DesktopTests.Check(d.status.Text==PausedHint&&d.refresh.AccessibleDescription==PausedHint&&poll.SessionPosts==1&&d.Paused&&original.SequenceEqual(poll.Queue),"F5, add, plan and selection actions leave global state alone");
            foreach(bool night in new[]{false,true}){
                d.SetTheme(night);
                d.ClientSize=new(d.LogicalToDeviceUnits(MinWidth),d.LogicalToDeviceUnits(MinHeight));
                d.ArrangeWindow();d.Render();Application.DoEvents();
                DesktopTests.Check(d.counts.Text=="自动同步已挂起"&&d.activityLabel.Text=="已全部暂停"&&d.pause.AccessibleName=="继续全部"&&
                    d.refresh.Right<d.pause.Left&&d.activityLabel.Bottom<=d.speed.Top&&d.counts.Bottom<=d.modes[0].Top&&
                    new Control[]{d.pause,d.refresh,d.activityLabel,d.counts}.All(c=>TextRenderer.MeasureText(c.Text,c.Font).Width<c.Width),
                    $"pause controls fit {d.DeviceDpi} DPI dark={night}");
                DesktopTests.Check(d.jobs.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)<=d.jobs.ClientSize.Width,
                    $"download columns fit at minimum width dark={night}");
                DesktopTests.Check((GetWindowLong(d.jobs.Handle,-16)&0x100000)==0,$"no native horizontal scrollbar at minimum width dark={night}");
                using var image=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(image,new Rectangle(Point.Empty,d.Size));
                image.Save($"pause-{night}.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            poll.SessionPaused=false;d.pauseRetry=0;Await(d.ResumeAtLogin(false));
            DesktopTests.Check(poll.SessionPaused&&d.Paused,"manual restart reasserts session pause");
            d.prefs.StrictPause=true;d.UpdateHead();Await(d.ToggleDownloads(true));
            DesktopTests.Check(poll.SessionPaused&&!d.pause.Enabled&&d.activityLabel.Text.Contains("严格暂停"),"strict hold prevents login resume");
            d.prefs.StrictPause=false;d.UpdateHead();
            poll.IgnoreSession=true;Await(d.ToggleDownloads());
            DesktopTests.Check(d.Paused&&d.pausePending&&d.pause.Enabled&&d.activityLabel.Text.Contains("未确认"),"bad readback preserves retry");
            d.initialFollowCheck=false;d.next=DateTime.MaxValue;
            poll.IgnoreSession=false;Await(d.ToggleDownloads());
            DesktopTests.Check(!poll.SessionPaused&&!d.Paused&&d.initialFollowCheck&&d.AutoSyncDue&&d.DirectSyncDue&&original.SequenceEqual(poll.Queue),"continue schedules catch-up and preserves stopped and failed torrents");
            DesktopTests.Check(d.speed.Text=="—"&&d.activityLabel.Text=="等待数据"&&d.jobs.Items[original[0].hash]!.SubItems[2].Text.Contains("等待数据"),"resume does not replay pre-pause speed");
            DesktopTests.Check(d.status.Text.Contains("保留单独暂停")&&d.jobs.Items[original[2].hash]!.SubItems[2].Text=="单独暂停",
                "resume distinguishes individually stopped tasks");
            var current=original[0];
            foreach(bool dark in new[]{false,true}){
                d.SetTheme(dark);d.ArrangeWindow();d.Render();Application.DoEvents();
                using var shot=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(shot,new Rectangle(Point.Empty,d.Size));
                shot.Save($"waiting-{dark}.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            d.tasks[current.hash]=current with{downloaded=1024};d.Render();
            DesktopTests.Check(d.speed.Text=="1.00 MiB/s"&&d.activityLabel.Text=="下载中"&&d.jobs.Items[current.hash]!.SubItems[2].Text.Contains("MiB/s"),"fresh bytes release the display even at unchanged rate and progress");
            d.tasks[current.hash]=current with{state="stoppedDL",downloaded=1024};d.Render();
            d.tasks[current.hash]=current with{progress=.21,downloaded=1024};d.Render();
            DesktopTests.Check(d.speed.Text=="—"&&d.activityLabel.Text=="等待数据","flushing completed pieces after individual stop is not a download");
            d.tasks[current.hash]=current with{downloaded=2048};d.Render();
            DesktopTests.Check(d.speed.Text=="1.00 MiB/s"&&FloatStatus([current with{dlspeed=0}],false,false,false,false)=="等待数据","individual resume and zero-rate float");
            d.tasks[current.hash]=current;
            d.prefs.AutoSync=d.syncButton.Checked=false;
            poll.FailSession=true;int posts=poll.SessionPosts;Await(d.ToggleDownloads());
            DesktopTests.Check(d.Paused&&d.pausePending&&poll.SessionPosts==posts+1&&original.SequenceEqual(poll.Queue),"ambiguous failure never falls back or replays");
            poll.FailSession=false;d.pauseRetry=0;Await(d.EnforcePause());
            DesktopTests.Check(poll.SessionPaused&&!d.pausePending&&d.counts.Text=="自动同步已关闭","retry confirms pause with switch off");
            Await(d.ToggleDownloads());
            DesktopTests.Check(!d.Paused&&!d.prefs.AutoSync&&!d.AutoSyncDue&&!d.DirectSyncDue&&d.refresh.Enabled,"manual sync remains enabled with automatic checks off");
            poll.SessionApi=false;Await(d.ToggleDownloads());
            DesktopTests.Check(d.prefs.Resume.Count==2&&poll.Queue.Take(3).All(Stopped),"unsupported qB records active tasks only");
            Await(d.SetSelectedPaused(true));Await(d.Act("stop"));
            DesktopTests.Check(d.prefs.Resume.Count==2,"individual stop cannot erase legacy resume set");
            poll.SessionApi=true;Await(d.ToggleDownloads());
            DesktopTests.Check(!d.Paused&&poll.Queue.Take(2).All(Active)&&poll.Queue.Skip(2).SequenceEqual(original.Skip(2)),"legacy pause survives upgrade without touching stopped or failed jobs");
            var old=d.state.Jobs.Values.First();
            var candidate=old with{Hash=new string('c',40),Folder=Path.Combine(Host.Root,"候选")};
            d.state.DirectSwitches[old.Key]=new(old,candidate,DirectSwitchPhase.Submitted,DateTime.UtcNow);
            poll.Queue.Add(poll.Queue[0] with{hash=candidate.Hash,save_path=candidate.Folder});
            Await(d.ToggleDownloads());Await(d.ToggleDownloads());
            DesktopTests.Check(!d.Paused&&Stopped(poll.Queue.Last())&&Active(poll.Queue.First()),"session resume holds unverified trial but preserves original");
            d.state.DirectSwitches.Clear();poll.Queue.RemoveAt(poll.Queue.Count-1);
            poll.SessionApi=false;Await(d.ToggleDownloads());
            var absent=poll.Queue[1];poll.Queue.RemoveAt(1);
            Await(d.ToggleDownloads());
            DesktopTests.Check(!d.Paused&&Active(poll.Queue[0])&&d.state.Jobs.Values.Any(j=>j.Hash==absent.hash)&&poll.Submitted.Count==0,
                "missing legacy hash cannot trap remaining jobs or cause a re-add");
            poll.SessionApi=true;
            d.working=true;d.UpdateHead();posts=poll.SessionPosts;
            DesktopTests.Check(d.pause.Enabled,"pause remains available during a batch");
            Await(d.ToggleDownloads());
            DesktopTests.Check(d.Paused&&d.pausePending&&State.Read().DownloadsPaused&&poll.SessionPosts==posts,"accept pause before batch finishes without concurrent mutations");
            d.working=false;Await(d.EnforcePause());
            DesktopTests.Check(poll.SessionPaused&&!d.pausePending&&poll.SessionPosts==posts+1,"enforce deferred pause after batch");
            Await(d.ToggleDownloads());
            d.state.Jobs.Clear();d.tasks.Clear();poll.Queue.Clear();
            DirectPlanStore.Data.Active=true;d.UpdateHead();
            DesktopTests.Check(d.pause.Enabled,"running plan alone permits pause");DirectPlanStore.Data.Active=false;
            d.busy=true;d.UpdateHead();
            DesktopTests.Check(d.pause.Enabled,"RSS lookup allows immediate pause");d.busy=false;
            var pending=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            DirectStore.All["901"]=new(){Id="901",Title="测试",Baseline=1};
            d.LookupEpisodes=(_,_,_)=>pending.Task;
            var sync=d.RefreshAll();
            DesktopTests.Check(!sync.IsCompleted&&d.pause.Enabled,"manual lookup permits pause");
            Await(d.ToggleDownloads());Await(d.ToggleDownloads());
            pending.SetResult(new([new DirectRelease("测试","测试",new string('b',40),"","",2,300,42)],""));
            Await(sync);
            DesktopTests.Check(!d.Paused&&poll.Submitted.Count==0&&d.state.Jobs.Count==0,"late lookup cannot dispatch across pause and resume");
        }finally{SynchronizationContext.SetSynchronizationContext(previous);d.Hide();}
    }
}
