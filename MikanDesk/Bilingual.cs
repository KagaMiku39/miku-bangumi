using System.Text.RegularExpressions;

// A second qB job owns a separate directory. Keep the original playable until
// the new single video and the persisted job mapping have both been verified.
partial class Desk {
    internal static bool SimplifiedDual(string title)=>
        Regex.IsMatch(title,@"(?i)(?:[简簡](?:繁)?(?:体|體|中)?(?:日|双语|雙語)|(?:简体|簡體|简中|簡中).{0,6}(?:日文|日语|日語)|(?:chs|gb|sc)(?:[_+. &/-]*(?:cht|big5|tc))?[_+. &/-]*(?:jpn?|ja)|\bjpsc\b|中日双语.{0,6}简)");
    static string EditionKey(string key)=>key+"-dual";
    void ConsiderBilingual(DirectSubscription sub,List<DirectRelease> rows,List<(DirectSubscription,DirectRelease)> pending){
        if(!prefs.UpgradeBilingual||Paused||rows.Count==0||sub.Baseline<0||state.Blocked.Contains(sub.Id))return;
        int ep=rows.Max(r=>r.Episode);
        string key=sub.Id+"-"+ep;
        if(ep<sub.Baseline||sub.Dismissed.Contains(ep)||!state.Jobs.TryGetValue(key,out var old)||
            state.Jobs.Values.Any(j=>IdOf(j.Key)==sub.Id&&j.Episode>ep)||
            state.Jobs.ContainsKey(EditionKey(key))||old.Local||old.Origin==JobOrigin.ManualMagnet||
            SimplifiedDual(old.Title)||state.ExternalJobs.ContainsKey(old.Hash)||state.DirectSwitches.GetValueOrDefault(key) is {Phase:not (DirectSwitchPhase.KeptOriginal or DirectSwitchPhase.Switched)})return;
        var candidates=rows.Where(r=>r.Episode==ep&&r.Source=="NYAA"&&r.Seeders>0&&r.Hash!=old.Hash&&
            r.Score is >=200 and <300&&SimplifiedDual(r.Title)&&!HasCredits(r.Title)&&Feed.Analyze(r.Title).episode==ep).ToArray();
        if(candidates.Length>0)pending.Add((sub,BestDirectRelease(candidates)));
    }
    async Task<int> StageBilingual(List<(DirectSubscription Sub,DirectRelease Release)> pending){
        if(pending.Count==0||Paused||working||quit)return 0;
        int count=0;
        try{
            await ConnectForQueue();
            var observed=(await client.List()).ToDictionary(t=>t.hash);
            foreach(var (sub,r) in pending){
                if(working||quit||Paused||!prefs.UpgradeBilingual)break;
                string key=sub.Id+"-"+r.Episode;
                string stage=EditionKey(key);
                if(!state.Jobs.TryGetValue(key,out var old)||state.Jobs.ContainsKey(stage)||
                    !observed.TryGetValue(old.Hash,out var original)||!Own(old,original)||original.progress<1||
                    DirectSwitchPolicy.Used(state,observed.Values,r.Hash))continue;
                try{
                    var bytes=await DirectHttp.GetByteArrayAsync(r.TorrentUrl);
                    var metadata=TorrentGuard.Inspect(bytes,r.Hash);
                    if(metadata.Files.Count(IsVideo)!=1)continue;
                    await directSubmission.WaitAsync();
                    try{
                        if(working||quit||Paused||!prefs.UpgradeBilingual||DirectStore.All.GetValueOrDefault(sub.Id)!=sub||
                            state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.ContainsKey(stage))continue;
                        var live=await client.List();
                        if(DirectSwitchPolicy.Used(state,live,r.Hash)||!live.Any(t=>Own(old,t)&&t.progress>=1))continue;
                        string folder=Path.Combine(old.Folder,"双语版-"+r.Episode+"-"+r.Hash[..8]);
                        if(!Same(Host.Root,Path.GetDirectoryName(old.Folder)!)||working||Paused||quit)continue;
                        DirectSwitchFiles.CreateExclusive(folder);
                        var candidate=old with{Key=stage,Hash=r.Hash,Title=r.Title,Folder=folder,Size=metadata.Size,Origin=JobOrigin.Bilingual};
                        state.Jobs.Add(stage,candidate);
                        try{state.Save();}catch{state.Jobs.Remove(stage);throw;}
                        await client.Add(bytes,folder,r.Hash);
                        count++;
                        Sync.Note($"双语升级 · {old.Name} 第 {r.Episode} 集 · 原版继续可用");
                    }finally{directSubmission.Release();}
                }catch(Exception ex){Sync.Note("双语升级未完成，保留原版 · "+Sync.Explain(ex));}
            }
        }catch(Exception ex){Sync.Note("双语升级 · "+Sync.Explain(ex));}
        return count;
    }
    static bool IsVideo(string name)=>Path.GetExtension(name).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v";
    bool checkingEdition;
    readonly Dictionary<string,long> retryEdition=new();
    bool CurrentEdition(Job job){
        string id=IdOf(job.Key);
        return prefs.UpgradeBilingual&&DirectStore.All.TryGetValue(id,out var sub)&&job.Episode>=sub.Baseline&&
            !sub.Dismissed.Contains(job.Episode)&&!state.Blocked.Contains(id)&&
            !state.Jobs.Values.Any(j=>IdOf(j.Key)==id&&j.Episode>job.Episode);
    }
    async Task CommitBilingual(){
        if(checkingEdition||!prefs.UpgradeBilingual||working||directWorking||directPlanning||quit||Paused)return;
        var nextJob=state.Jobs.Values.FirstOrDefault(j=>j.Origin==JobOrigin.Bilingual&&retryEdition.GetValueOrDefault(j.Hash)<=Environment.TickCount64&&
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
            var videos=await client.CompletedVideos(nextJob.Hash);
            if(videos.Length!=1||!IsVideo(videos[0]))return;
            var file=new FileInfo(Path.GetFullPath(Path.Combine(nextJob.Folder,videos[0])));
            if(!file.FullName.StartsWith(nextJob.Folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                !file.Exists||file.Length==0)return;
            ClientItem.CheckParents(file.DirectoryName!);
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint)||quit||Paused||working||!CurrentEdition(nextJob)||
                state.Jobs.GetValueOrDefault(key)!=old||state.Jobs.GetValueOrDefault(nextJob.Key)!=nextJob)return;
            state.EditionBackups[old.Hash]=old;
            state.Jobs.Remove(nextJob.Key);
            state.Jobs[key]=nextJob with{Key=key,Origin=old.Origin};
            try{state.Save();}
            catch{state.Jobs[key]=old;state.Jobs[nextJob.Key]=nextJob;state.EditionBackups.Remove(old.Hash);throw;}
            retryEdition.Remove(nextJob.Hash);
            status.Text=$"已切换简日双语 · {old.Name} 第 {old.Episode} 集";
            Sync.Note(status.Text+" · 原版保留在 "+old.Folder);
            Render();
        }catch(Exception ex){Sync.Note("双语版核对失败 · "+Sync.Explain(ex));}
        finally{checkingEdition=false;}
    }
}
