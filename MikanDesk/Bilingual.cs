using System.Text.RegularExpressions;

// A second qB job owns a separate directory. Keep the original playable until
// the new single video and the persisted job mapping have both been verified.
partial class Desk {
    internal static bool SimplifiedDual(string title)=>
        Regex.IsMatch(title,@"(?i)(?:[简簡](?:繁)?(?:体|體|中)?(?:日|双语|雙語)|(?:简体|簡體|简中|簡中).{0,6}(?:日文|日语|日語)|(?:chs|gb|sc)(?:[_+. &/-]*(?:cht|big5|tc))?[_+. &/-]*(?:jpn?|ja)|\bjpsc\b|中日双语.{0,6}简)");
    static string EditionKey(string key)=>key+"-dual";
    async Task<int> StageBilingual(List<(DirectSubscription Sub,DirectRelease Release)> pending){
        int revision=pauseRevision;
        if(pending.Count==0||PausedQueue||working||quit)return 0;
        int count=0;
        try{
            await ConnectForQueue();
            var observed=(await client.List()).ToDictionary(t=>t.hash);
            foreach(var (sub,r) in pending){
                if(working||quit||PausedQueue||revision!=pauseRevision||!prefs.UpgradeBilingual||DirectPlanStore.Data.Active)break;
                string key=sub.Id+"-"+r.Episode;
                string stage=EditionKey(key);
                if(!state.Jobs.TryGetValue(key,out var old)||!CanUpgrade(sub,old)||state.Jobs.ContainsKey(stage)||
                    !observed.TryGetValue(old.Hash,out var original)||!Own(old,original)||original.progress<1||
                    DirectSwitchPolicy.Used(state,observed.Values,r.Hash))continue;
                var proposed=old with{Title=r.Title,Hash=r.Hash,ReleaseSource=r.Source};
                EditionNotice(old,proposed,"发现简日双语候选");
                try{
                    var bytes=await DirectHttp.GetByteArrayAsync(r.TorrentUrl);
                    var metadata=TorrentGuard.Inspect(bytes,r.Hash);
                    if(metadata.Files.Count(IsVideo)!=1){EditionNotice(old,proposed,"双语文件不符，保留原版");continue;}
                    await directSubmission.WaitAsync();
                    try{
                        if(working||quit||Paused||!prefs.UpgradeBilingual||DirectStore.All.GetValueOrDefault(sub.Id)!=sub||
                            state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.ContainsKey(stage))continue;
                        var live=await client.List();
                        if(DirectSwitchPolicy.Used(state,live,r.Hash)||!live.Any(t=>Own(old,t)&&t.progress>=1))continue;
                        string folder=Path.Combine(old.Folder,"双语版-"+r.Episode+"-"+r.Hash[..8]);
                        if(revision!=pauseRevision||DirectPlanStore.Data.Active||!CanUpgrade(sub,old)||DirectStore.All.GetValueOrDefault(sub.Id)!=sub||
                            state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.ContainsKey(stage)||!Same(Host.Root,Path.GetDirectoryName(old.Folder)!)||working||Paused||quit)continue;
                        DirectSwitchFiles.CreateExclusive(folder);
                        var candidate=old with{Key=stage,Hash=r.Hash,Title=r.Title,ReleaseSource=r.Source,Folder=folder,Size=metadata.Size,FileName="",MatchChinese=false,SubtitleGroup=null,SubtitleLanguage=null,Origin=JobOrigin.Bilingual};
                        state.Jobs.Add(stage,candidate);
                        try{state.Save();}catch{state.Jobs.Remove(stage);throw;}
                        await client.Add(bytes,folder,r.Hash);
                        EditionNotice(old,candidate,"双语暂存中，原版可用");
                        count++;
                        Sync.Note($"双语升级 · {old.Name} 第 {r.Episode} 集 · 简日双语 · {DirectSpeeds.Group(r.Title)} · {r.Seeders} 种 · 原版继续可用");
                    }finally{directSubmission.Release();}
                }catch(Exception ex){
                    // A lost add reply does not prove qB rejected the job. Keep the persisted
                    // mapping for reconciliation, never submit a duplicate on that basis.
                    if(state.Jobs.GetValueOrDefault(stage) is {} saved&&saved.Hash==r.Hash)
                        EditionNotice(old,saved,"双语提交待确认，原版可用");
                    else EditionNotice(old,proposed,"双语暂存失败，保留原版");
                    Sync.Note("双语升级未完成，保留原版 · "+Sync.Explain(ex));}
            }
        }catch(Exception ex){Sync.Note("双语升级 · "+Sync.Explain(ex));}
        return count;
    }
    static bool IsVideo(string name)=>Path.GetExtension(name).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v";
    bool checkingEdition;
    readonly Dictionary<string,long> retryEdition=new();
    bool CurrentEdition(Job job){
        string id=IdOf(job.Key);
        return DirectStore.All.TryGetValue(id,out var sub)&&state.Jobs.TryGetValue(id+"-"+job.Episode,out var old)&&
            CanUpgrade(sub,old)&&!state.ExternalJobs.ContainsKey(job.Hash)&&!DirectPlanStore.Data.Active;
    }
    void SaveEdition(Job old,Job nextJob,Action save){
        string key=old.Key;
        state.EditionBackups[old.Hash]=old;
        state.Jobs.Remove(nextJob.Key);
        state.Jobs[key]=nextJob with{Key=key,Origin=old.Origin};
        try{save();}
        catch{state.Jobs[key]=old;state.Jobs[nextJob.Key]=nextJob;state.EditionBackups.Remove(old.Hash);throw;}
    }
    async Task CommitBilingual(){
        if(checkingEdition||!prefs.UpgradeBilingual||working||directWorking||directPlanning||quit||Paused)return;
        var nextJob=state.Jobs.Values.Where(j=>j.Origin==JobOrigin.Bilingual&&CurrentEdition(j))
            .OrderByDescending(j=>j.Episode).FirstOrDefault(j=>retryEdition.GetValueOrDefault(j.Hash)<=Environment.TickCount64&&
            tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&t.progress>=1&&t.state is "stoppedUP" or "pausedUP" or "uploading" or "stalledUP" or "queuedUP");
        if(nextJob==null)return;
        checkingEdition=true;
        retryEdition[nextJob.Hash]=Environment.TickCount64+2500;
        try{
            string key=IdOf(nextJob.Key)+"-"+nextJob.Episode;
            if(!CurrentEdition(nextJob)||EditionKey(key)!=nextJob.Key||!state.Jobs.TryGetValue(key,out var old)||old.Local||
                !tasks.TryGetValue(old.Hash,out var original)||!Own(old,original)||original.progress<1||
                !Same(nextJob.Folder,Path.Combine(old.Folder,"双语版-"+old.Episode+"-"+nextJob.Hash[..8]))||
                !DirectSwitchFiles.Isolated(nextJob,tasks[nextJob.Hash]))return;
            int revision=pauseRevision;
            var videos=await client.CompletedVideos(nextJob.Hash);
            if(revision!=pauseRevision||quit||PausedQueue||working||directWorking||directPlanning||!CurrentEdition(nextJob)||
                state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.GetValueOrDefault(nextJob.Key)!=nextJob||
                !tasks.TryGetValue(nextJob.Hash,out var current)||!Own(nextJob,current)||current.progress<1||
                current.state is not ("stoppedUP" or "pausedUP" or "uploading" or "stalledUP" or "queuedUP"))return;
            if(videos.Length!=1||!IsVideo(videos[0])){EditionNotice(old,nextJob,"双语核验失败，保留原版");return;}
            var file=new FileInfo(Path.GetFullPath(Path.Combine(nextJob.Folder,videos[0])));
            if(!file.FullName.StartsWith(nextJob.Folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                !file.Exists||file.Length==0){EditionNotice(old,nextJob,"双语文件异常，保留原版");return;}
            ClientItem.CheckParents(file.DirectoryName!);
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint)||revision!=pauseRevision||quit||PausedQueue||working||directWorking||directPlanning||!CurrentEdition(nextJob)||
                !tasks.TryGetValue(old.Hash,out original)||!Own(old,original)||original.progress<1||
                !tasks.TryGetValue(nextJob.Hash,out var ready)||!Own(nextJob,ready)||ready.progress<1||!DirectSwitchFiles.Isolated(nextJob,ready)||
                state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.GetValueOrDefault(nextJob.Key)!=nextJob)return;
            SaveEdition(old,nextJob,state.Save);
            EditionNotice(old,nextJob,"已升级简日双语");
            retryEdition.Remove(nextJob.Hash);
            status.Text=$"已切换简日双语 · {old.Name} 第 {old.Episode} 集";
            Sync.Note(status.Text+" · 原版保留在 "+old.Folder);
            Render();
        }catch(Exception ex){
            if(state.Jobs.GetValueOrDefault(IdOf(nextJob.Key)+"-"+nextJob.Episode) is {} retained&&retained.Hash!=nextJob.Hash)
                EditionNotice(retained,nextJob,"双语核验失败，保留原版");
            Sync.Note("双语版核对失败 · "+Sync.Explain(ex));}
        finally{checkingEdition=false;}
    }
}
