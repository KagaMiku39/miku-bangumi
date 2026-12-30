using System.Diagnostics;
using NAudio.CoreAudioApi;

using NAudio.CoreAudioApi.Interfaces;
partial class Desk {
    record PlaybackTarget(string Hash,int Pid,DateTime Started,string? File);
    PlaybackTarget? playerTarget;
    void TrackPlayer(string hash,Process? process,string? file){
        playerTarget=null;
        if(process==null||testing)return;
        try{playerTarget=new(hash,process.Id,process.StartTime,file);}
        catch(Exception ex)when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
    }
    // A launch alone does not prove playback. Do not use desktop-wide sound or last-viewed pages.
    string? Watching(){
        if(playerTarget is not {} target||state.AutomaticOrder.Count!=0||Paused)return null;
        var job=state.Jobs.Values.FirstOrDefault(j=>j.Hash==target.Hash);
        if(job==null||state.ExternalJobs.ContainsKey(job.Hash)||state.Blocked.Contains(IdOf(job.Key)))return null;
        if(target.File==null&&streams?.Has(target.Hash)!=true)return null;
        try{
            using var player=Process.GetProcessById(target.Pid);
            if(player.HasExited||player.StartTime!=target.Started){playerTarget=null;return null;}
            if(target.File!=null&&!TitleShows(player.MainWindowTitle,target.File))return null;
            using var devices=new MMDeviceEnumerator();
            using var endpoint=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            var sessions=endpoint.AudioSessionManager.Sessions;
            for(int i=0;i<sessions.Count;i++){
                using var session=sessions[i];
                if(session.GetProcessID==target.Pid&&session.State==AudioSessionState.AudioSessionStateActive)
                    return IdOf(job.Key);
            }
        }catch(Exception ex)when(ex is not OutOfMemoryException){/* Unknown player state never grants priority. */}
        return null;
    }
    Dictionary<string,string> WaitingShows(Dictionary<string,Transfer> live){
        var shows=new Dictionary<string,string>();
        foreach(var j in state.Jobs.Values){
            if(j.Local||j.ExtraLabel!=null||j.Origin is not (JobOrigin.AutoFollow or JobOrigin.Legacy)||
                !live.TryGetValue(j.Hash,out var t)||!Own(j,t)||t.priority<=0||t.progress>=1||t.state!="queuedDL"||
                PackHoldStore.Held.Contains(j.Hash)||state.Replaced.ContainsKey(j.Key))continue;
            var id=IdOf(j.Key);
            if(state.Blocked.Contains(id)||DirectStore.All.GetValueOrDefault(id)?.Dismissed.Contains(j.Episode)==true)continue;
            shows[j.Hash]=id;
        }
        return shows;
    }
    // The title must name the launched file itself: "1" may not match "11.mp4" or "01.mp4".
    static bool TitleShows(string title,string file){
        if(file.Length==0)return false;
        for(int at=title.IndexOf(file,StringComparison.OrdinalIgnoreCase);at>=0;
            at=title.IndexOf(file,at+1,StringComparison.OrdinalIgnoreCase)){
            int end=at+file.Length;
            if((at==0||!char.IsLetterOrDigit(title[at-1]))&&(end==title.Length||!char.IsLetterOrDigit(title[end])))return true;
        }
        return false;
    }
    // A new swap may supersede older steps of the same show, but must never leave a pair that still
    // needs restoring without its record.
    bool OrphansTracked(PlaybackStep move,string[] order,Dictionary<string,string> shows,string? playing){
        var target=order.ToArray();
        int a=Array.IndexOf(target,move.Raised),b=Array.IndexOf(target,move.Before);
        if(a<0||b<0)return true;
        (target[a],target[b])=(target[b],target[a]);
        foreach(var step in state.PlaybackSteps){
            if(shows.GetValueOrDefault(step.Raised)==playing)continue;
            int now=Array.IndexOf(order,step.Raised);
            if(now<0||now+1>=order.Length||order[now+1]!=step.Before)continue;
            int after=Array.IndexOf(target,step.Raised);
            if(after<0||after+1>=target.Length||target[after+1]!=step.Before)return true;
        }
        return false;
    }
    static PlaybackStep? NextPlaybackStep(string[] queue,Dictionary<string,string> shows,string playing){
        for(int i=1;i<queue.Length;i++){
            if(shows.GetValueOrDefault(queue[i])==playing&&shows.TryGetValue(queue[i-1],out var previous)&&previous!=playing)
                return new(queue[i],queue[i-1]);
        }
        return null;
    }
    // Only adjacent, still queued auto-follow slots may swap. Never cross a fixed slot.
    Task<bool> SchedulePlayback()=>SchedulePlayback(Watching);
    async Task<bool> SchedulePlayback(Func<string?> current){
        var changes=state.PlaybackSteps;
        if(state.AutomaticOrder.Count!=0){
            if(changes.Count>0){changes.Clear();state.Save();}
            return false;
        }
        bool Busy()=>Paused||busy||working||directPlanning||directWorking||quit||!StableLink||DirectPlanStore.Data.Active;
        if(Busy())return changes.Count!=0;
        string? playing=current();
        if(changes.Count==0&&playing==null)return false;
        try{
            var order=QueuePriority.Snapshot(tasks.Values);
            var shows=WaitingShows(tasks);
            PlaybackStep? move=null;
            bool restore=false;
            int originalCount=changes.Count;
            while(changes.Count>0){
                var step=changes[^1];
                int raised=Array.IndexOf(order,step.Raised);
                if(raised>=0&&raised+1<order.Length&&order[raised+1]==step.Before&&
                    shows.TryGetValue(step.Raised,out var show)&&shows.ContainsKey(step.Before)){
                    if(show!=playing){move=step;restore=true;}
                    break;
                }
                if(raised>=0&&raised+1<order.Length&&order[raised+1]==step.Before&&
                    (Stopped(tasks[step.Raised])||Stopped(tasks[step.Before]))){
                    // A stopped member cannot be moved. Keep the pair tracked and let another eligible
                    // swap run only when it leaves every pair that still needs restoring adjacent.
                    break;
                }
                // A completed task or a new user order supersedes this pair.
                changes.RemoveAt(changes.Count-1);
            }
            if(changes.Count!=originalCount)state.Save();
            if(!restore&&playing!=null){
                move=NextPlaybackStep(order,shows,playing);
                if(move!=null&&OrphansTracked(move,order,shows,playing))move=null;
            }
            if(move==null)return changes.Count>0||playing!=null&&shows.ContainsValue(playing);
            var live=(await client.List()).ToDictionary(t=>t.hash);
            var allowed=WaitingShows(live);
            if(Busy()||state.AutomaticOrder.Count!=0||current()!=playing||
                !allowed.ContainsKey(move.Raised)||!allowed.ContainsKey(move.Before)||
                !order.SequenceEqual(QueuePriority.Snapshot(live.Values)))return true;
            if(!restore){
                changes.Add(move);
                try{state.Save();}catch{changes.RemoveAt(changes.Count-1);throw;}
            }
            var target=order.ToArray();
            int a=Array.IndexOf(target,move.Raised),b=Array.IndexOf(target,move.Before);
            (target[a],target[b])=(target[b],target[a]);
            await QueuePriority.Apply(client,order,target,[move.Raised,move.Before],
                rows=>WaitingShows(rows).Keys.ToHashSet(),verified=>tasks=verified);
            if(restore){changes.RemoveAt(changes.Count-1);state.Save();}
        }catch(Exception ex){Sync.Note("播放优先顺序待核对 · "+Sync.Explain(ex));}
        return true;
    }
}
