partial class Desk {
    bool matching;
    readonly Dictionary<string,long> subtitleRetry=new(StringComparer.OrdinalIgnoreCase);
    async Task MatchFinished(){
        if(matching||testing||IsDisposed)return;
        var job=state.Jobs.Values.FirstOrDefault(j=>j.MatchChinese&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&
            t.progress>=1&&subtitleRetry.GetValueOrDefault(j.Hash)<=Environment.TickCount64);
        if(job==null)return;
        matching=true;
        subtitleRetry[job.Hash]=Environment.TickCount64+3600000;
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var token=timeout.Token;
            int saved=0,skipped=0;
            var videos=await client.CompletedVideos(job.Hash);
            foreach(string name in videos){
                if(IsDisposed||state.Jobs.GetValueOrDefault(job.Key)!=job)return;
                var video=Path.GetFullPath(Path.Combine(job.Folder,name));
                bool Safe(){
                    if(!video.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)||
                        !video.StartsWith(Path.TrimEndingDirectorySeparator(job.Folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                        !File.Exists(video)||File.GetAttributes(video).HasFlag(FileAttributes.ReparsePoint))return false;
                    for(var d=Directory.GetParent(video);d!=null;d=d.Parent){
                        if(d.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
                        if(Same(d.FullName,Host.Root))return true;
                    }
                    return false;
                }
                if(!Safe()||SubtitleCatalog.HasSidecar(video))continue;
                (long Until,SubtitleEntry Entry,byte[] Data) cached;
                lock(subtitleCache)cached=subtitleCache.GetValueOrDefault(job.Hash);
                SubtitleCatalog.Prepared data;
                if(cached.Until>Environment.TickCount64&&job.Origin!=JobOrigin.ManualMagnet&&
                    VideoStem(job.Title).Equals(Path.GetFileNameWithoutExtension(video),StringComparison.OrdinalIgnoreCase)){
                    data=await Task.Run(()=>SubtitleCatalog.AlignWithSpeech(video,cached.Entry,cached.Data,token),token);
                }else{
                    var entry=await AutoCatalog.Find(Path.GetFileNameWithoutExtension(video),token);
                    if(entry==null){skipped++;continue;}
                    data=await SubtitleCatalog.Prepare(video,entry,token);
                }
                if(!data.Verified){skipped++;continue;}
                if(IsDisposed||state.Jobs.GetValueOrDefault(job.Key)!=job||!Safe())return;
                await SubtitleCatalog.Save(video,data.Entry,data.Data,token);
                if(videos.Length==1&&!IsDisposed&&state.Jobs.GetValueOrDefault(job.Key)==job){
                    state.Jobs[job.Key]=job with{SubtitleGroup=data.Entry.Source,SubtitleLanguage=data.Entry.Language};
                    state.Save();
                }
                saved++;
            }
            if(skipped==0)subtitleRetry[job.Hash]=long.MaxValue;
            else if(!quit&&!IsDisposed)status.Text=$"{job.Name} · 字幕待核对，稍后重试。已有外挂可在选集播放中调时";
            if(saved+skipped>0)Sync.Note($"字幕 · 已保存 {saved} 集 · 未确认 {skipped} 集");
        }catch(Exception ex){Sync.Note("字幕匹配中断 · "+ex.GetType().Name);}
        finally{matching=false;}
    }
}
