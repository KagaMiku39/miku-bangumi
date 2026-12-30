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
        DesktopTests.Check(!TitleShows("1-2.mp4","1.mp4")&&!TitleShows("2-1.mp4","1.mp4")&&!TitleShows("1 [1080p].mp4","1.mp4"),
            "episode ranges and annotated names are not the launched file");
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
        Step("4");Step("4");
        poll.Queue[2]=poll.Queue[2] with{state="downloading"};
        Step(null);
        desk.state.PlaybackSteps=State.Read().PlaybackSteps;
        DesktopTests.Check(desk.state.PlaybackSteps.Count==2,"active neighbor keeps both restore records across restart");
        poll.Queue[2]=poll.Queue[2] with{state="queuedDL"};
        Step(null);Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"return to queue restores both steps");
        Step("2");
        poll.Queue[1]=poll.Queue[1] with{state="stoppedDL"};
        Step("4");
        poll.Queue[3]=poll.Queue[3] with{state="stoppedDL"};
        poll.Queue[1]=poll.Queue[1] with{state="queuedDL"};
        Step(null);
        DesktopTests.Check(poll.Queue[0].hash==hashes[0]&&poll.Queue[3].state=="stoppedDL"&&
            desk.state.PlaybackSteps.Count==1,"newer paused pair leaves unrelated restoration free");
        poll.Queue[3]=poll.Queue[3] with{state="queuedDL"};
        Step(null);
        DesktopTests.Check(poll.Queue.Select(t=>t.hash).SequenceEqual(hashes),"both independent pairs restored");
        Step("4");
        desk.state.Blocked.Add("4");
        int previousPosts=poll.Posts;
        Step(null);
        DesktopTests.Check(desk.state.PlaybackSteps.Count==0&&previousPosts==poll.Posts,
            "blocked show releases stale promotion record without moving blocked tasks");
        DesktopTests.Check(!TitleShows("Show_1.mp4","1.mp4")&&!TitleShows("1.5.mp4","1.mp4"),"reject partial title tokens");
        DesktopTests.Check(!TitleShows("1-2.mp4","1.mp4")&&!TitleShows("2-1.mp4","1.mp4")&&!TitleShows("1 [1080p].mp4","1.mp4"),
            "episode ranges and annotated names are not the launched file");
        // DSH R3 低：窗口标题必须命中本次启动的文件本身
        DesktopTests.Check(TitleShows("1.mp4 - PotPlayer","1.mp4")&&!TitleShows("11.mp4 - PotPlayer","1.mp4")&&
            TitleShows("[字幕组] 番剧 - 01.mkv - PotPlayer","[字幕组] 番剧 - 01.mkv")&&!TitleShows("番剧 - 011","[字幕组] 番剧 - 01.mkv")&&
            TitleShows("番剧 - 01 - VLC media player","番剧 - 01.mkv")&&
            !TitleShows("1.mkv - PotPlayer","1.mp4")&&!TitleShows("PotPlayer",""),"window title must name the launched file exactly");
    }
}
