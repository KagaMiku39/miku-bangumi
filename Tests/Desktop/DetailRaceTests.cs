partial class Desk {
    void CheckDetailRace(DirectSubscription sub,string hash,StreamingDeskQb qb){
        string key=sub.Id+"-1";
        var job=state.Jobs[key];
        state.Jobs.Remove(key);tasks.Remove(hash);
        DetailDates=(_,_)=>Task.FromResult(new List<Broadcast>{new("bgm:123",1,"","正片",new DateOnly(2020,1,1))});
        int queries=0;
        DetailSearch=(_,_)=>{
            if(++queries==2)state.Jobs[key]=job;
            return Task.FromResult(new SearchResult([],""));
        };
        using var timer=new System.Windows.Forms.Timer{Interval=100};
        Exception? error=null;
        timer.Tick+=(_,_)=>{
            timer.Stop();
            var f=OwnedForms.Single(d=>d.Text=="选集播放");
            try{
                var btn=f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().Single();
                DesktopTests.Check(btn.EpisodeStatus=="已播无源","REQ-084 missing before concurrent add");
                btn.PerformClick();
                var start=Environment.TickCount64;
                while(!f.Controls.OfType<SoftButton>().Single(b=>b.Name=="detailSync").Enabled){
                    Application.DoEvents();
                    if(Environment.TickCount64-start>5000)throw new TimeoutException();
                }
                DesktopTests.Check(queries==2&&Streams.Has(hash)&&qb.Adds==1,"REQ-084 reload waits for concurrent job without second click");
            }catch(Exception ex){error=ex;}finally{f.Close();}
        };
        timer.Start();
        OpenDetails(sub.Id,sub.Title);
        if(error!=null)throw error;
        jobs.Items.Cast<ListViewItem>().Single(i=>i.Name==hash).Selected=true;
        StreamPump(Act("leave"));
    }
}
