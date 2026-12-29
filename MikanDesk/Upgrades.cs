partial class Desk {
    bool upgrading;
    // Better releases are staged only when every current download has finished.
    // The old task stays in qBittorrent while the replacement downloads; once the
    // replacement is complete, obsolete files are removed and the job is replaced.
    async Task AdvanceUpgrades(){
        if(!prefs.MikanEnabled||upgrading||busy||working||updating||Paused)return;
        if(state.Upgrades.Count==0&&state.Replaced.Count==0)return;
        upgrading=true;
        try{
            bool AllDone()=>state.Jobs.Values.Where(j=>!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash))
                .All(j=>tasks.TryGetValue(j.Hash,out var t)&&t.progress>=1);
            if(state.Replaced.Count>0){
                if(!AllDone())return;
                foreach(var pair in state.Replaced.ToArray()){
                    if(!state.Jobs.TryGetValue(pair.Key,out var current)){state.Replaced.Remove(pair.Key);continue;}
                    string[] oldFiles;
                    try{oldFiles=await client.Files(pair.Value.Hash);}catch{oldFiles=[];}
                    string[] newFiles;
                    try{newFiles=await client.Files(current.Hash);}catch{continue;}
                    if(Paused)return;
                    if(newFiles.Length==0)continue;
                    await client.RemoveLinks([pair.Value.Hash]);
                    string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(pair.Value.Folder))+Path.DirectorySeparatorChar;
                    foreach(string relative in oldFiles.Where(x=>!newFiles.Contains(x,StringComparer.OrdinalIgnoreCase))){
                        string target=Path.GetFullPath(Path.Combine(pair.Value.Folder,relative));
                        if(target.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&File.Exists(target))File.Delete(target);
                    }
                    state.Replaced.Remove(pair.Key);
                    Sync.Note($"已用更优版本替换：{current.Name} 第 {current.Episode} 集 · {current.Title}");
                }
                state.Save();nextView=DateTime.MinValue;
                status.Text=state.Replaced.Count==0?"已替换为更优版本。":$"还有 {state.Replaced.Count} 项等待替换。";
                Render();return;
            }
            if(state.Upgrades.Count==0||!AllDone())return;
            foreach(var pair in state.Upgrades.ToArray()){
                if(Paused)return;
                string key=pair.Key;
                if(!state.Jobs.TryGetValue(key,out var old)||old.Local){state.Upgrades.Remove(key);continue;}
                try{
                    status.Text=$"正在获取更优版本 · {old.Name} 第 {old.Episode} 集";
                    var seed=await Feed.Fetch(pair.Value.Entry.Url);
                    if(Paused)return;
                    TorrentGuard.Inspect(seed,pair.Value.Entry.Hash);
                    Directory.CreateDirectory(old.Folder);
                    Downloader.StoreSeed(pair.Value.Entry.Hash,seed);
                    await client.Add(seed,old.Folder,pair.Value.Entry.Hash);
                    state.Replaced[key]=old;
                    state.Jobs[key]=old with{Title=pair.Value.Entry.Title,Hash=pair.Value.Entry.Hash,ReleaseDay=Feed.ReleaseDay(pair.Value.Entry),Size=pair.Value.Entry.Size};
                    state.Upgrades.Remove(key);state.Pending.Remove(key);state.Choices.Remove(key);
                    state.Save();
                    Sync.Note($"发现更优版本，已在全部当前下载完成后开始下载：{old.Name} 第 {old.Episode} 集 · {pair.Value.Entry.Title}");
                }catch(Exception error){
                    if(Paused)return;
                    state.Upgrades.Remove(key);state.Save();
                    Sync.Note($"更优版本添加失败 · {old.Name} 第 {old.Episode} 集 · "+Sync.Explain(error));
                }
            }
            status.Text="更优版本已加入下载，完成后再替换旧文件。";
        }catch(Exception error){Sync.Note("自动替换 · "+Sync.Explain(error));}
        finally{upgrading=false;nextView=DateTime.MinValue;}
    }
}
