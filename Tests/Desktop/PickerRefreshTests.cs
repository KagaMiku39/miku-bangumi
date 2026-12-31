partial class Desk {
    void CheckSharedHash(Episode episode,SoftButton button){
        var other=episode.Job! with{Key="960300002-1",MainVideo="other.mkv"};
        File.WriteAllBytes(Path.Combine(other.Folder,other.MainVideo!),Fixtures.Mkv(8<<20,256<<10,false));
        state.Jobs[other.Key]=other;
        button.PerformClick();
        state.Jobs.Remove(other.Key);
        DesktopTests.Check(Streams.Has(episode.Hash),"REQ-060 selected episode does not launch another record's main video for the same hash");
    }
    void CheckPickerRefresh(StreamingDeskQb qb,SoftButton[] buttons,Episode a,Episode b){
        var active=buttons[0];
        var path=Path.Combine(qb.Folder,"complete.mkv");
        File.WriteAllBytes(path,Fixtures.Mkv(8<<20,256<<10,false));
        var completed=b.Job! with{MainVideo="complete.mkv"};
        state.Jobs[b.Key]=completed;
        tasks[b.Hash]=tasks[b.Hash] with{state="missingFiles"};
        bool ready=EpisodeOption(b with{Job=completed},true).Complete;
        var main=Play(b.Hash,completed);StreamPump(main);
        tasks[b.Hash]=tasks[b.Hash] with{state="downloading",progress=0.8};
        bool extras=EpisodeOption(b with{Job=completed},true).Complete;
        state.DownloadsPaused=true;
        tasks[a.Hash]=qb.Row() with{state="stoppedDL"};
        var reuse=Play(a.Hash);StreamPump(reuse);
        state.DownloadsPaused=false;
        void PauseRow(bool pause){
            tasks[a.Hash]=qb.Row() with{state=pause?"stoppedDL":"downloading"};
            StreamPump(Task.Delay(1200));
        }
        PauseRow(true);
        bool paused=active.ForeColor==muted;
        PauseRow(false);
        bool restored=active.ForeColor==Color.White;
        PauseRow(true);
        buttons[1].PerformClick();
        bool stayed=active.ForeColor==muted&&buttons[1].ForeColor==Color.White;
        tasks[a.Hash]=qb.Row();
        DesktopTests.Check(paused&&restored&&stayed,"REQ-060 paused palette survives switching and restores on resume");
        DesktopTests.Check(ready&&main.Result&&extras,"REQ-060 previously verified main stays playable during extras download or missing extras");
        DesktopTests.Check(reuse.Result&&qb.Starts==0&&qb.Stops==0,"REQ-060 global pause reuses existing session without resuming");
    }
}
