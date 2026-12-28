using System.Net.Http;

// REQ-022: the built-in pause/resume controls must reflect what they can
// actually do. Once the global pause has no recorded tasks left, the control
// must not stay enabled as "继续下载" while clicking it would resume nothing.
partial class Desk {
    internal static void ExercisePauseConsistency(){
        var poll=new PlanPoll{Queue=[]};
        using var http=new HttpClient(poll){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        try{
            DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
            desk.state.Jobs.Clear();desk.state.Blocked.Clear();desk.state.DownloadsPaused=false;desk.prefs.Resume.Clear();
            string name="暂停一致性";
            for(int ep=1;ep<=2;ep++){
                string key="860300000-"+ep;
                desk.state.Jobs[key]=new Job(key,name,ep,"测试",(860300000+ep).ToString("x40"),Path.Combine(Host.Root,Feed.FolderName(name)));
            }
            var jobs=desk.state.Jobs.Values.ToArray();
            poll.Queue=jobs.Select(j=>new Transfer(j.Hash,j.Name,"downloading",.2,0,"",j.Folder,100)).ToList();
            desk.tasks=poll.Queue.ToDictionary(t=>t.hash);
            var stop=desk.ToggleDownloads();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(!stop.IsCompleted){Application.DoEvents();if(watch.ElapsedMilliseconds>5000)throw new TimeoutException();Thread.Sleep(1);}
            stop.GetAwaiter().GetResult();
            DesktopTests.Check(desk.Paused&&desk.prefs.Resume.Count==2&&poll.Queue.All(Stopped),"REQ-022 global pause records both running tasks");
            // The user then pauses the remaining tasks individually, removing
            // them from the global resume set while the pause flag stays set.
            desk.prefs.Resume.Clear();desk.prefs.Save();
            desk.tasks=poll.Queue.ToDictionary(t=>t.hash);desk.Render();
            DesktopTests.Check(desk.Paused&&!poll.Queue.Any(Active)&&!desk.pause.Enabled&&desk.pause.Text=="暂停下载",
                "REQ-022 with no globally paused tasks the continue control is disabled instead of promising a resume");
        }finally{desk.Hide();}
    }
}
