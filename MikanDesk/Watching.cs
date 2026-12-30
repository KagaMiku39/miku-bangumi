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
    Dictionary<string,string> WaitingShows(Dictionary<string,Transfer> live,HashSet<string>? tracked=null){
        var shows=new Dictionary<string,string>();
        foreach(var j in state.Jobs.Values){
            if(j.Local||j.ExtraLabel!=null||j.Origin is not (JobOrigin.AutoFollow or JobOrigin.Legacy)||
                !live.TryGetValue(j.Hash,out var t)||!Own(j,t)||t.priority<=0||t.progress>=1||
                state.Replaced.ContainsKey(j.Key))continue;
            var id=IdOf(j.Key);
            if(state.Blocked.Contains(id)||DirectStore.All.GetValueOrDefault(id)?.Dismissed.Contains(j.Episode)==true)continue;
            tracked?.Add(j.Hash);
            if(t.state=="queuedDL"&&!PackHoldStore.Held.Contains(j.Hash))shows[j.Hash]=id;
        }
        return shows;
    }
    // Match the whole launch name. Ignore only known player decorations, never a
    // punctuation boundary inside another episode name such as "1-2.mp4".
    static bool TitleShows(string title,string file){
        if(string.IsNullOrWhiteSpace(file))return false;
        string stem=Path.GetFileNameWithoutExtension(file);
        bool Matches(string value)=>value.Equals(file,StringComparison.OrdinalIgnoreCase)||
            (stem.Length>0&&value.Equals(stem,StringComparison.OrdinalIgnoreCase));
        if(Matches(title))return true;
        foreach(string suffix in new[]{" - PotPlayer"," - VLC media player"," - VLC 媒体播放器"," - mpv"," - MPC-HC"," - MPC-BE"})
            if(title.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)&&Matches(title[..^suffix.Length]))return true;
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
    PlaybackStep? NextPlaybackStep(string[] queue,Dictionary<string,string> shows,string playing){
        for(int i=1;i<queue.Length;i++){
            if(shows.GetValueOrDefault(queue[i])==playing&&shows.TryGetValue(queue[i-1],out var previous)&&previous!=playing){
                var candidate=new PlaybackStep(queue[i],queue[i-1]);
                if(!OrphansTracked(candidate,queue,shows,playing))return candidate;
            }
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
            var tracked=new HashSet<string>();
            var shows=WaitingShows(tasks,tracked);
            PlaybackStep? move=null;
            int restoreIndex=-1;
            int originalCount=changes.Count;
            // Only independent swaps commute. A temporary pause, check or active download
            // must preserve the whole chain involving either participant, even across restart.
            var reserved=new HashSet<string>();
            for(int i=changes.Count-1;i>=0;i--){
                var step=changes[i];
                // User exclusions and changes of ownership end our authority to undo a swap.
                if(!tracked.Contains(step.Raised)||!tracked.Contains(step.Before)){
                    changes.RemoveAt(i);
                    continue;
                }
                if(!reserved.Contains(step.Raised)&&!reserved.Contains(step.Before)){
                    int raised=Array.IndexOf(order,step.Raised);
                    if(raised<0||raised+1>=order.Length||order[raised+1]!=step.Before){
                        changes.RemoveAt(i);
                        continue;
                    }
                    if(shows.TryGetValue(step.Raised,out var show)&&show!=playing&&shows.ContainsKey(step.Before)){
                        move=step;
                        restoreIndex=i;
                        break;
                    }
                }
                reserved.Add(step.Raised);
                reserved.Add(step.Before);
            }
            if(changes.Count!=originalCount)state.Save();
            bool restore=restoreIndex>=0;
            if(!restore&&playing!=null)move=NextPlaybackStep(order,shows,playing);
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
            if(restore){changes.RemoveAt(restoreIndex);state.Save();}
        }catch(Exception ex){Sync.Note("播放优先顺序待核对 · "+Sync.Explain(ex));}
        return true;
    }
}
