partial class Desk {
    bool CollectionAdded(string hash)=>tasks.Keys.Concat(state.ExternalJobs.Keys)
        .Concat(state.Jobs.Values.Select(j=>j.Hash)).Contains(hash,StringComparer.OrdinalIgnoreCase);
    const string AddedMessage="该资源已添加，不会重复下载或更改原任务。";
    void FillPreview(QueueList files,CollectionFile[] entries,string[] paths,string hash,bool duplicate,Label detail){
        files.Items.Clear();
        files.CheckBoxes=!duplicate;
        files.Columns[0].Text=duplicate?"序号":"选择";
        files.AccessibleName=duplicate?"已添加资源，只读预览":"选集预览";
        if(duplicate){
            var matches=state.Jobs.Values.Where(j=>hash.Equals(j.Hash,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            var selected=matches is [{Origin:JobOrigin.ManualMagnet,ManualVideos:{Length:>0} videos}]
                ?videos.ToHashSet(StringComparer.OrdinalIgnoreCase):null;
            if(selected!=null&&(!selected.IsSubsetOf(paths)||selected.Count!=matches[0].ManualVideos!.Length))selected=null;
            detail.Text=selected==null?"没有可核对的选集记录，请在原任务中查看。":
                $"原任务选中 {selected.Count} / {paths.Length} 个视频 · 选中不代表下载完成";
            for(int i=0;i<paths.Length;i++)
                entries[i]=entries[i] with{Status=selected==null?"未知":selected.Contains(paths[i])?"已选":"未选",Missing=false};
        }
        files.Items.AddRange(entries.Select((x,i)=>new ListViewItem(new[]{duplicate?(i+1).ToString():"",x.Episode,x.Name,x.Status}){Tag=x,ToolTipText=x.Name}).ToArray());
    }
    async Task<byte[]?> PreviewSeed(string key,string query,Label note,CancellationToken token){
        if(!CollectionAdded(key)){
            var trackers=ManualTrackers(query,key);
            var seed=await client.PreviewMagnet(key,trackers,Host.Root,token);
            return TorrentGuard.ManualSeed(seed,trackers);
        }
        note.Text=AddedMessage+" 选集范围未知。";
        try{return await Downloader.CachedPreview(key,token);}
        catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return null;}
    }
    // Never forward the raw query, credentials or arbitrary network destinations.
    internal static string[] ManualTrackers(string query,string key){
        if(!query.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||query.Contains('#'))return [];
        var fields=query[8..].Split('&');
        var topics=fields.Where(s=>s.StartsWith("xt=",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(topics.Length!=1||!topics[0].StartsWith("xt=urn:btih:",StringComparison.OrdinalIgnoreCase)||
            topics[0].Contains('?')||!TryMagnetHash("?"+topics[0],out var hash)||hash!=key)return [];
        return fields.Where(s=>s.StartsWith("tr=",StringComparison.OrdinalIgnoreCase))
            .Select(s=>Uri.UnescapeDataString(s[3..])).Intersect(PublicTrackers).ToArray();
    }
    static string Summary(CollectionFile[] entries)=>entries.Length==1?"1 个视频 · "+entries[0].Status:
        $"{entries.Length} 个视频 · 缺集 {entries.Count(x=>x.Missing)} · 左下角全选含已有、特典和手选项";
    static int UpdateConsent(QueueList files,CollectionFile[] entries,SwitchBox allowExisting,Label note,bool invalidFolder,int changing,bool check){
        int existing=files.CheckedIndices.Cast<int>().Count(i=>i!=changing&&entries[i].Status=="已有");
        if(check&&entries[changing].Status=="已有")existing++;
        allowExisting.Checked=false;
        allowExisting.Visible=existing>0;
        note.Width=files.LogicalToDeviceUnits(existing>0?315:entries.Any(x=>x.Missing)?540:688);
        if(!invalidFolder)note.Text=existing>0?$"含 {existing} 个已有集，请确认是否下载":Summary(entries);
        return existing;
    }
}
