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
        Locate(history.First(n=>n.Hash=="b"));
        DesktopTests.Check(jobPicked.SetEquals(["b"]),"locates the selected download");
    }
}
