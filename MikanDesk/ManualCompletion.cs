partial class Desk {
    // One read-only request per poll. Manual tasks predating SelectedEpisode
    // can be repaired by the same path without scanning or renaming media.
    readonly Dictionary<string,long> manualRetry=new();
    bool recordingManual;
    bool CompletedManual(Job j)=>j is {Origin:JobOrigin.ManualMagnet,Local:false}&&
        tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&t.progress==1&&
        t.state is "uploading" or "forcedUP" or "stalledUP" or "pausedUP" or "stoppedUP" or "queuedUP";
    internal static Job? WithManualFiles(Job job,TorrentFile[] files){
        if(files.Length is 0 or >1024||files.Any(f=>f==null||string.IsNullOrWhiteSpace(f.name)))return null;
        var paths=new List<string>();
        long size=0;
        foreach(var f in files){
            if(f.priority<=0||!StreamProbe.IsVideo(f.name))continue;
            if(f.progress!=1||f.size<=0||f.size>(16L<<30)-size||!StreamFiles.SafeRelative(f.name,out var name)||
                name.Any(char.IsControl)||paths.Contains(name,StringComparer.OrdinalIgnoreCase))return null;
            paths.Add(name);size+=f.size;
        }
        if(paths.Count==0)return null;
        string single=paths.Count==1?paths[0]:"";
        // Older records may only have a basename or the top-level batch folder.
        if(job.FileName.Length>0){
            if(!StreamFiles.SafeRelative(job.FileName,out var old))return null;
            if(single.Length>0){
                if(!old.Equals(single,StringComparison.OrdinalIgnoreCase)&&
                    !old.Equals(Path.GetFileName(single),StringComparison.OrdinalIgnoreCase)&&
                    !single.StartsWith(old+"/",StringComparison.OrdinalIgnoreCase))return null;
            }else if(!paths.All(p=>p.StartsWith(old+"/",StringComparison.OrdinalIgnoreCase)))return null;
        }
        // Size may have included unselected files or sidecars. Use only the
        // selected videos. Never replace an explicit label with a filename guess.
        var number=job.SelectedEpisode is null or "—"?SelectionNumber(paths.ToArray()):job.SelectedEpisode;
        return job with{FileName=single,Size=size,SelectedEpisode=number,
            ManualVideos=paths.ToArray()};
    }
    async Task RecordManualCompletion(){
        if(recordingManual||IsDisposed||quit||busy||working)return;
        long now=Environment.TickCount64;
        foreach(var expired in manualRetry.Where(pair=>pair.Value<=now).Select(pair=>pair.Key).ToArray())manualRetry.Remove(expired);
        var job=state.Jobs.Values.FirstOrDefault(j=>CompletedManual(j)&&
            (j.Size<=0||j.ManualVideos is null or {Length:0})&&!manualRetry.ContainsKey(j.Hash));
        if(job==null)return;
        recordingManual=true;
        manualRetry[job.Hash]=now+60000;
        try{
            var files=await client.FilesDetail(job.Hash);
            if(IsDisposed||quit||working||busy||!ReferenceEquals(state.Jobs.GetValueOrDefault(job.Key),job)||!CompletedManual(job))return;
            if(WithManualFiles(job,files) is not {} saved)return;
            state.Jobs[job.Key]=saved;
            try{state.Save();}catch{state.Jobs[job.Key]=job;throw;}
            manualRetry.Remove(job.Hash);
        }catch(Exception ex)when(CleanupError(ex)||ex is NotSupportedException){
            Sync.Note("手动任务完成信息待重试 · "+ex.GetType().Name);
        }finally{recordingManual=false;}
    }
}
