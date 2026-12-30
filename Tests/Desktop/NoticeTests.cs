partial class Desk {
    internal static void ExercisePlaybackPriority(){
        var poll=new PlanPoll{Queue=[]};
        using var http=new System.Net.Http.HttpClient(poll){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.state.Jobs.Clear();
        string[] hashes=Enumerable.Range(41,5).Select(n=>n.ToString("x40")).ToArray();
        for(int i=0;i<hashes.Length;i++){
            var j=new Job($"{i+1}-1","演示",1,"示例",hashes[i],"folder",Origin:JobOrigin.AutoFollow);
            desk.state.Jobs[j.Key]=j;
            poll.Queue.Add(new(j.Hash,j.Title,i==0?"downloading":i==4?"stoppedDL":"queuedDL",.1,0,"",j.Folder,20,priority:i+1));
        }
        void Step(string? show){
            desk.tasks=poll.Queue.ToDictionary(t=>t.hash);
            var task=desk.SchedulePlayback(()=>show);
            while(!task.IsCompleted){Application.DoEvents();Thread.Sleep(5);}
            task.GetAwaiter().GetResult();
        }
        Step(null);Step("4");Step("4");Step("4");
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(new[]{hashes[0],hashes[3],hashes[1],hashes[2],hashes[4]}),"playing show ahead of waiting jobs only");
        DesktopTests.Check(State.Read().PlaybackSteps.Count==2,"priority steps survive restart");
        desk.state.PlaybackSteps=State.Read().PlaybackSteps;
        Step(null);Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes)&&desk.state.PlaybackSteps.Count==0,"stop restores original order");
        desk.state.AutomaticOrder.Add(hashes[2]);Step("4");
        DesktopTests.Check(poll.Posts==4,"manual order untouched");
        desk.state.AutomaticOrder.Clear();
        desk.state.ExternalJobs[hashes[2]]="external";Step("4");
        DesktopTests.Check(poll.Posts==4,"external task stays fixed");
        desk.state.ExternalJobs.Clear();
        poll.FailAt=5;Step("4");Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes)&&desk.state.PlaybackSteps.Count==0,"lost reply rolls back without replay");
        Step("4");
        poll.Queue[2]=poll.Queue[2] with{state="stoppedDL"};
        Step(null);
        DesktopTests.Check(desk.state.PlaybackSteps.Count==1,"paused pair held without resuming it");
        poll.Queue[2]=poll.Queue[2] with{state="queuedDL"};
        Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"resume restores the pair");
        Step("4");
        poll.Queue[3]=poll.Queue[3] with{state="stoppedDL"};
        Step("4");
        DesktopTests.Check(poll.Queue[1].hash==hashes[3]&&poll.Queue[3].hash==hashes[2]&&poll.Queue[3].state=="stoppedDL",
            "paused task behind cannot block the next eligible pair");
        Step(null);Step(null);
        poll.Queue[3]=poll.Queue[3] with{state="queuedDL"};
        Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"restore around a temporarily stopped follower");
        // DSH R3 高：被单独暂停的提优对不得卡住其他可交换对，也不得因新提优而失去跟踪
        poll.Queue[0]=poll.Queue[0] with{state="queuedDL"};
        Step("4");
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(new[]{hashes[0],hashes[1],hashes[3],hashes[2],hashes[4]}),"single promotion ahead of its follower");
        poll.Queue[2]=poll.Queue[2] with{state="stoppedDL"};
        int postsBefore=poll.Posts;
        Step("2");Step("2");
        DesktopTests.Check(poll.Posts>postsBefore&&poll.Queue.Select(t=>t.hash).SequenceEqual(new[]{hashes[1],hashes[0],hashes[3],hashes[2],hashes[4]}),
            "paused pair does not block an unrelated promotion");
        poll.Queue[2]=poll.Queue[2] with{state="queuedDL"};
        Step(null);Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"resumed pair still restores the original order");
        Step("4");Step("4");
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(new[]{hashes[0],hashes[3],hashes[1],hashes[2],hashes[4]}),"two promotions repeat the same order");
        poll.Queue[1]=poll.Queue[1] with{state="stoppedDL"};
        postsBefore=poll.Posts;
        Step("3");Step("3");
        DesktopTests.Check(poll.Posts==postsBefore,"a swap that would orphan a paused pair is skipped");
        poll.Queue[1]=poll.Queue[1] with{state="queuedDL"};
        Step(null);Step(null);Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"paused pair still restores after it resumes");
        // DSH R3 低：窗口标题必须命中本次启动的文件本身
        DesktopTests.Check(TitleShows("1.mp4 - PotPlayer","1")&&!TitleShows("11.mp4 - PotPlayer","1")&&
            TitleShows("[字幕组] 番剧 - 01.mkv - PotPlayer","番剧 - 01")&&!TitleShows("番剧 - 011","番剧 - 01")&&
            !TitleShows("PotPlayer",""),"window title must name the launched file exactly");
    }
    internal void ExerciseNotices(){
        ShowInTaskbar=false;Opacity=0;Show();
        var old=new Job("2000000001-1","示例番剧 - 24",1,"示例番剧 - 24 · 1 集","sample","folder",Origin:JobOrigin.ManualMagnet);
        state.Jobs[old.Key]=old;
        SelectPage(Page.Downloads);
        DesktopTests.Check(jobs.Items[0].SubItems[1].Text=="24","manual magnet - 24 must not display 01");
        DesktopTests.Check(SelectionNumber(["示例 S01E03.mkv","示例 S01E04.mkv"])=="合集"&&
            SelectionNumber(["示例 - 02.5.mkv"])=="—"&&SelectionNumber(["示例番剧 - 24 [1080p].mkv"])=="24","batch, half episode and release suffix");
        var first=new Job("101-5","星空列车",5,"[纸飞机] 星空列车 - 05 [简中]","a","folder",Origin:JobOrigin.AutoFollow);
        var second=new Job("102-7","四月的风",7,"[风铃] 四月的风 - 07 [简日双语]","b","folder",Origin:JobOrigin.AutoFollow);
        foreach(var j in new[]{first,second}){
            state.Jobs[j.Key]=j;
            tasks[j.Hash]=new Transfer(j.Hash,j.Title,"queuedDL",0,0,"",j.Folder,100);
        }
        var past=first with{Key="103-4",Hash="past"};
        state.Jobs[past.Key]=past;
        tasks[past.Hash]=tasks[first.Hash] with{hash=past.Hash,state="stoppedUP",progress=1};
        ObserveTransfers();ObserveTransfers();
        DesktopTests.Check(history.Count==2&&pendingNotices.Count==0,"initial snapshot and repeat stay quiet");
        NewEpisode(first,"蜜柑");NewEpisode(second,"追番");NewEpisode(first,"蜜柑");
        DesktopTests.Check(history.Count==4,"duplicate sync is quiet");
        DesktopTests.Check(pendingNotices.Count==2,"multi-show batch");
        tasks[first.Hash]=tasks[first.Hash] with{state="downloading"};
        ObserveTransfers();
        tasks[first.Hash]=tasks[first.Hash] with{state="stoppedUP",progress=1};
        ObserveTransfers();ObserveTransfers();
        DesktopTests.Check(history.Count(n=>n.Status=="已完成")==1,"completion once");
        var dual=first with{Title="[纸飞机] 星空列车 - 05 [简日双语]",Hash="c"};
        EditionNotice(first,dual,"发现简日双语候选");EditionNotice(first,dual,"发现简日双语候选");
        DesktopTests.Check(history.Count(n=>n.Status.Contains("候选"))==1&&!history.Any(n=>n.Status.Contains("已升级")),"candidate not upgrade");
        EditionNotice(first,dual,"双语暂存中，原版可用");
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);OpenUpdates();Application.DoEvents();
            using var shot=new Bitmap(noticeWindow!.Width,noticeWindow.Height);
            noticeWindow.DrawToBitmap(shot,noticeWindow.ClientRectangle);
            shot.Save(dark?"notice-dark.png":"notice-light.png",System.Drawing.Imaging.ImageFormat.Png);
            noticeWindow.Close();
        }
        search.Text="空结果";filter=3;
        void Click(ContextMenuStrip menu)=>menu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="追番动态").PerformClick();
        Click(tray.ContextMenuStrip!);Application.DoEvents();
        var opened=noticeWindow!;
        using var floating=new FloatWindow(Display,()=>{},updates:OpenUpdates);
        Click(floating.ContextMenuStrip!);Application.DoEvents();
        DesktopTests.Check(opened==noticeWindow&&opened.Visible&&!opened.Modal&&Enabled,"both menus share non-modal window");
        var toggle=opened.Controls.OfType<SwitchBox>().Single();
        DesktopTests.Check(toggle.Checked&&pendingNotices.Count>0,"notifications enabled by default");
        toggle.Checked=false;
        int count=history.Count;
        Record(second,"已暂停","示例");
        DesktopTests.Check(!LibraryPrefs.Read().DesktopNotices&&pendingNotices.Count==0&&history.Count==count+1,
            "mute persists and clears queued balloons but keeps history");
        opened.Close();
        Click(floating.ContextMenuStrip!);Application.DoEvents();
        DesktopTests.Check(noticeWindow!=opened&&noticeWindow!.Visible,"floating menu reopens after close");
        toggle=noticeWindow!.Controls.OfType<SwitchBox>().Single();
        DesktopTests.Check(!toggle.Checked,"mute survives reopening");
        toggle.Checked=true;
        DesktopTests.Check(LibraryPrefs.Read().DesktopNotices&&pendingNotices.Count==0,"unmute never replays old events");
        noticeList!.SelectedItem=history.First(n=>n.Hash=="b");
        noticeWindow!.Controls.OfType<SoftButton>().Single(b=>b.Text=="定位到下载").PerformClick();
        Application.DoEvents();
        DesktopTests.Check(jobPicked.SetEquals(["b"]),"locates the selected download");
        tasks[second.Hash]=tasks[second.Hash] with{state="error"};
        ObserveTransfers();
        DesktopTests.Check(history[0].Status=="下载失败","failed episode identified");
        EditionNotice(first,dual,"已升级简日双语");
        state.Jobs[first.Key]=dual;
        tasks[dual.Hash]=tasks[first.Hash] with{hash=dual.Hash};
        ObserveTransfers();
        DesktopTests.Check(history[0].Status=="已升级简日双语"&&history[0].Detail.Contains("→"),"final switch outranks duplicate completion");
        DirectStore.All["104"]=new(){Id="104",Title="长夜",Baseline=3,Dismissed=[4]};
        var before=state.Jobs.Keys.ToHashSet();
        foreach(int n in new[]{2,3,4,5}){
            string key="104-"+n;
            state.Jobs[key]=first with{Key=key,Hash=key,Episode=n,ReleaseSource="NYAA"};
        }
        int total=history.Count;
        NotifyFollow(before);NotifyFollow(before);
        DesktopTests.Check(history.Count==total+1&&history[0].Key=="104-5"&&history[0].Detail.Contains("NYAA"),"source retained; baseline and dismissed excluded");
    }
}
