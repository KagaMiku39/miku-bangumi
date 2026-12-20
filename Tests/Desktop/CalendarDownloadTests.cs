partial class Desk{
    internal void ExerciseCalendarDownloads(PlanPoll poll){
        DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
        state.Jobs.Clear();state.Blocked.Clear();state.DownloadsPaused=true;
        prefs.Resume.Clear();prefs.MikanEnabled=false;
        ShowInTaskbar=false;Opacity=0;Show();CalendarView();
        var row=new Airing("yuc-202610-1","星河快递","",1,"");
        calendarGrid.Bind([row]);
        int last=3;
        LookupEpisodes=(sub,after,backfill)=>Task.FromResult(new SearchResult(Enumerable.Range(1,last).Select(i=>{
            string hash=(500+i).ToString("x40");
            return new DirectRelease("测试","星河快递",hash,"","magnet:?xt=urn:btih:"+hash,i,350,400000000);
        }).ToList(),""));
        void Click(int index){
            var rect=calendarGrid.Card(0);
            typeof(CalendarGrid).GetMethod("OnMouseClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
                .Invoke(calendarGrid,[new MouseEventArgs(MouseButtons.Right,1,rect.Left+6,rect.Top+6,0)]);
            calendarGrid.actions.Items[index].PerformClick();calendarGrid.actions.Close();
            Pump();
        }
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>3000)throw new TimeoutException();}while(directWorking||working);
        }
        Render();
        DesktopTests.Check(!pause.Enabled&&Paused,"empty saved pause is inert and retained on opening");
        Click(0);
        DesktopTests.Check(DirectStore.All.Values.Single().Baseline==3&&latestButton.Enabled&&poll.Submitted.Count==0,"calendar follow only records baseline");
        refresh.PerformClick();Pump();
        DesktopTests.Check(status.Text.Contains("暂无新集")&&status.Text.Contains("补最新集")&&poll.Submitted.Count==0,"manual sync reports no new release");
        Click(0);
        DesktopTests.Check(DirectStore.All.Count==0,"calendar unfollow");
        Click(1);
        DesktopTests.Check(state.Jobs.Values.Single().Episode==3&&DirectStore.All.Count==0&&poll.Submitted.Count==1&&!Paused&&pause.Enabled,"one-off latest starts without subscription after empty pause");
        last=4;Click(2);
        DesktopTests.Check(DirectStore.All.Count==1&&state.Jobs.Values.Any(j=>j.Episode==4)&&poll.Submitted.Count==2,"follow and latest downloads exactly once");
        latestButton.PerformClick();Pump();
        DesktopTests.Check(poll.Submitted.Count==2,"latest button never walks back through history");
        bool clicked=false;
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(f=>f.Text=="选集下载");
            var submit=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("下载所选"));
            var episodes=dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<SoftButton>().ToList();
            DesktopTests.Check(episodes.Count==2&&!submit.Enabled&&episodes.All(b=>b.Text!="第 3 集"),"only missing episodes are selectable");
            episodes.Single(b=>b.Text=="第 2 集").PerformClick();
            clicked=true;submit.PerformClick();
        }));
        Click(3);
        DesktopTests.Check(clicked&&poll.Submitted.Count==3&&state.Jobs.Values.Any(j=>j.Episode==2),"calendar selection submits only requested episode");
        state.DownloadsPaused=true;last=5;
        DirectStore.All.Values.Single().Dismissed.Add(5);
        latestButton.PerformClick();Pump();
        DesktopTests.Check(poll.Submitted.Count==3,"removed latest skipped");
        last=6;latestButton.PerformClick();Pump();
        DesktopTests.Check(Paused&&prefs.Resume.Contains(506.ToString("x40"))&&poll.Queue!.Last().state=="stoppedDL","new episode respects populated pause queue");
        foreach(var t in tasks.Values.ToList())tasks[t.hash]=t with{progress=1,state="stoppedUP"};
        Render();DesktopTests.Check(!pause.Enabled,"completed queue disables global pause");
        Hide();
    }
}
