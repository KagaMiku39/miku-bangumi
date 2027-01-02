using System.Text;
using System.Text.RegularExpressions;

// Overlap metadata requests, but validate and submit episodes in the chosen order.
// Early exit (pause, space limit) leaves at most two read-only requests in flight.
static class SeedBatch {
    internal record Result(byte[]? Data,Exception? Error){
        internal byte[] Require()=>Data??throw (Error??new InvalidDataException());
    }
    static async Task<Result> Read(Entry? e,Func<string,Task<byte[]>> fetch){
        if(e==null)return new(null,null);
        try{
            if(!Regex.IsMatch(e.Hash,@"\A[0-9a-f]{40}\z")||!e.Url.EndsWith("/"+e.Hash+".torrent",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            return new(await fetch(e.Url),null);
        }catch(Exception ex){return new(null,ex);}
    }
    internal static IEnumerable<(T,Task<Result>)> Ordered<T>(IEnumerable<T> source,Func<T,Entry?> select,
        Func<string,Task<byte[]>> fetch,Func<bool> paused)=>Prefetch(source,item=>Read(select(item),fetch),paused);
    internal static IEnumerable<(T,Task<Result>)> Prefetch<T>(IEnumerable<T> source,Func<T,Task<Result>> read,Func<bool> paused){
        using var iterator=source.GetEnumerator();
        var window=new Queue<(T,Task<Result>)>();
        while(!paused()){
            while(window.Count<3&&iterator.MoveNext()){
                var item=iterator.Current;
                window.Enqueue((item,read(item)));
            }
            if(window.Count==0)yield break;
            yield return window.Dequeue();
        }
    }
}

class Sync(State state,Downloader client) {
    // Tests supply an in-memory transport and an isolated folder.
    internal Func<string?> Watching {get;init;}=()=>null;
    internal Func<Series,int[]> Today {get;init;}=_=>[];
    internal IEnumerable<Series> HistoryOrder(IEnumerable<Series> items){
        var playing=Watching();
        return items.OrderByDescending(s=>s.Id==playing).ThenByDescending(s=>Today(s).Any(ep=>{
            string key=s.Id+"-"+ep;
            return !state.Jobs.ContainsKey(key)&&!state.Pending.ContainsKey(key)&&!state.Choices.ContainsKey(key);
        }));
    }
    internal Action<Job>? Added {get;init;}
    internal Func<string,Task<byte[]>> ReadUrl {get;init;}=Feed.Fetch;
    internal IReadOnlySet<string> LatestOnly {get;init;}=new HashSet<string>();
    internal string Library {get;init;}=Host.Root;
    internal Func<string,long> FreeBytes {get;init;}=folder=>new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace;
    public static string Explain(Exception error) => error switch {
        OperationCanceledException => "连接超时，请检查网络",
        System.Net.Http.HttpRequestException e when e.StatusCode!=null => $"服务器返回 HTTP {(int)e.StatusCode}",
        System.Net.Http.HttpRequestException => "连接失败，请检查网络或下载器",
        System.Xml.XmlException => "服务器没有返回有效的 RSS，请检查订阅链接",
        FolderConflictException => "同名目录已存在或目录不安全，未写入，请检查下载目录",
        InvalidDataException => "数据格式或校验未通过",
        UnauthorizedAccessException => "文件无法写入",
        IOException => "文件或下载任务写入失败",
        _ => error.GetType().Name
    };
    public static void Note(string message){
        try{
            if(File.Exists("同步记录.txt") && new FileInfo("同步记录.txt").Length>512000)
                File.Move("同步记录.txt","上次同步记录.txt",true);
            var safe=Regex.Replace(message.ReplaceLineEndings(" "),@"(?i)(token\s*=)[^&\s]+","$1***");
            File.AppendAllText("同步记录.txt",$"{DateTime.Now:MM-dd HH:mm:ss}   {safe}\r\n");
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
    }
    public static IEnumerable<(Series series,Entry entry)> Pick(IEnumerable<(Series series,Entry entry)> candidates) =>
        candidates.GroupBy(p=>(p.series.Id,p.entry.Number)).Select(g=>g.OrderByDescending(p=>p.entry.Score).ThenByDescending(p=>p.entry.Size).First())
            .OrderByDescending(p=>p.entry.Score>=300?3:p.entry.Score>=200?2:p.entry.Score>=100?1:0).ThenByDescending(p=>p.entry.Number).ThenBy(p=>p.series.Name);

    // Metadata/history pages are independent read-only GETs. Use up to eight at
    // once to cut first-sync latency without flooding Mikan.
    internal Func<bool>? Interrupted {get;init;}
    bool Halted=>state.DownloadsPaused||Interrupted?.Invoke()==true;
    async Task<int> Gather<T,R>(IEnumerable<T> sources,Func<T,Task<R>> fetch,
        Action<T,R> accept,Action<T,Exception> failed,Action<int> progress,int maxActive=8){
        int errors=0,done=0;
        var work=new Queue<T>(sources);
        async Task<(T Item,R? Result,Exception? Error)> TryOne(T item){
            try{return (item,await fetch(item),null);}
            catch(Exception e){return (item,default,e);}
        }
        var active=new List<Task<(T Item,R? Result,Exception? Error)>>();
        while(work.Count>0||active.Count>0){
            if(Halted)break;
            while(work.Count>0&&active.Count<maxActive)active.Add(TryOne(work.Dequeue()));
            var completed=await Task.WhenAny(active);
            active.Remove(completed);
            var result=await completed;
            if(result.Error==null)accept(result.Item,result.Result!);
            else{errors++;failed(result.Item,result.Error);}
            progress(++done);
        }
        return errors;
    }
    static string Group(Series s)=>s.Id+"#"+s.Group;
    static string Key(Series s,Entry e)=>s.Id+"-"+e.Number;

    public async Task<string> Run(string feed,Action<string> status,Action? valid=null,Action<Series>? preview=null,
        Func<Job,byte[],Task<string?>>? dispatch=null,Func<Job,bool>? queueOnly=null){
        if(!Feed.Personal(feed))throw new ArgumentException();
        if(Halted)return "已全部暂停";
        status("正在读取蜜柑个人订阅…");
        var latest=Feed.Parse(await ReadUrl(feed));
        if(Halted)return "已全部暂停";
        valid?.Invoke();
        var host=new Uri(feed).Host;
        var groups=latest.GroupBy(e=>e.SeriesKey).ToArray();
        var all=new List<(Series series,Entry entry)>();
        var current=new Dictionary<string,Series>();
        Note($"读取到 {latest.Count} 条符合条件的发布，核对 {groups.Length} 组记录。");
        status($"读取到 {latest.Count} 条符合条件的发布，正在识别 {groups.Length} 组记录…");
        int errors=await Gather(groups,async g=>{
            if(state.Groups.TryGetValue(g.Key,out var cached))return cached;
            var page=await ReadUrl($"https://{host}/Home/Episode/{g.First().Hash}");
            return Feed.Identify(Encoding.UTF8.GetString(page));
        },(g,s)=>{
            state.Groups[g.Key]=s;
            if(state.Blocked.Contains(s.Id))return;
            if(current.TryAdd(Group(s),s))preview?.Invoke(s);
            all.AddRange(g.Select(e=>(s,e)));
        },(_,e)=>Note("识别字幕组 · "+Explain(e)),n=>status($"核对订阅 {n}/{groups.Length}"));
        if(Halted)return "已全部暂停";
        var history=current.Values.Where(s=>!state.Covered.Contains(Group(s))&&!LatestOnly.Contains(s.Id)).ToArray();
        var covered=new HashSet<string>();
        if(history.Length>0){
            status($"查询往期 0/{history.Length}");
            errors+=await Gather(HistoryOrder(history).ToArray(),async s=>Feed.Parse(await ReadUrl(Feed.History(host,s))),(s,older)=>{
                // A successful empty history is still complete: remember it so
                // later syncs do not spend seconds re-querying the same group.
                covered.Add(Group(s));
                if(state.Blocked.Contains(s.Id))return;
                if(older.Count==0){Note($"查询往期 · {s.Name} 暂无符合条件的旧集");return;}
                all.AddRange(older.Select(e=>(s,e)));
            },(s,e)=>Note($"查询往期 · {s.Name} · {Explain(e)}"),n=>status($"查询往期 {n}/{history.Length}"));
        }
        if(Halted)return "已全部暂停";
        // Complete history and pending choices are committed together. A later download
        // failure or a subtitle wait must never make every group fetch history again.
        foreach(var id in state.Blocked)state.ClearPending(id);
        foreach(var key in state.Jobs.Keys){
            state.Pending.Remove(key);state.Choices.Remove(key);state.Wait.Remove(key);
        }
        var hashes=state.Jobs.Values.Select(j=>j.Hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var p in state.Pending.Values.Concat(state.Choices.Values))
            if(current.ContainsKey(Group(p.Series)))all.Add((p.Series,p.Entry));
        var active=all.Where(x=>!state.Blocked.Contains(x.series.Id)).ToList();
        var last=active.GroupBy(p=>p.series.Id).ToDictionary(g=>g.Key,g=>g.Max(p=>p.entry.Number));
        // A partial feed can contain a late release of a much older episode.
        // Include the local library even when the newest title has left the RSS.
        foreach(var j in state.Jobs.Values){
            var id=j.Key.Split('-')[0];
            if(LatestOnly.Contains(id)&&last.TryGetValue(id,out int n))last[id]=Math.Max(n,j.Episode);
        }
        foreach(var p in state.Pending.Values.Concat(state.Choices.Values)){
            var id=p.Series.Id;
            if(LatestOnly.Contains(id)&&last.TryGetValue(id,out int n))last[id]=Math.Max(n,p.Entry.Number);
        }
        var ready=new List<(Job Job,Entry Entry)>();
        int waiting=0,added=0;
        foreach(var (s,e) in Pick(active)){
            string key=Key(s,e);
            if(state.Jobs.TryGetValue(key,out var incumbent)){
                state.Pending.Remove(key);state.Wait.Remove(key);state.Choices.Remove(key);
                if(!incumbent.Local&&!state.ExternalJobs.ContainsKey(incumbent.Hash)&&e.Hash!=incumbent.Hash&&
                    (e.Score>Feed.Analyze(incumbent.Title).score||e.Score==Feed.Analyze(incumbent.Title).score&&e.Size>incumbent.Size))
                    state.Upgrades[key]=new(s,e);
                continue;
            }
            if(!hashes.Add(e.Hash)){
                state.Pending.Remove(key);state.Wait.Remove(key);state.Choices.Remove(key);
                continue;
            }
            state.Pending[key]=new(s,e);
            Job job;
            try{job=new(key,s.Name,e.Number,e.Title,e.Hash,state.FolderFor(s,Library),Feed.ReleaseDay(e),false,"",e.Size);}
            catch(Exception error){errors++;Note($"{s.Name} 第 {e.Number} 集 · "+Explain(error));continue;}
            if((LatestOnly.Contains(s.Id)&&e.Number<last[s.Id])||queueOnly?.Invoke(job)==true){
                state.Choices[key]=state.Pending[key];state.Pending.Remove(key);state.Wait.Remove(key);
                continue;
            }
            state.Choices.Remove(key);
            if(e.Score<100&&e.Number==last[s.Id]){
                state.Wait.TryAdd(key,DateTime.UtcNow);
                if(DateTime.UtcNow-state.Wait[key]<TimeSpan.FromHours(12)){waiting++;continue;}
            }
            state.Wait.Remove(key);
            ready.Add((job,e));
        }
        state.Covered.UnionWith(covered);
        state.Save();
        Note($"已识别 {last.Count} 部，待选 {state.Choices.Count} 集，待下载 {ready.Count} 集。");
        if(ready.Count>0&&!Halted){
            status("连接内置下载器…");await client.Connect();
            var existing=await client.List();
            long budget=FreeBytes(Library)-(20L<<30)-existing.Sum(t=>t.amount_left);
            int index=0;
            var known=existing.ToDictionary(t=>t.hash,StringComparer.OrdinalIgnoreCase);
            string? playing=Watching();
            foreach(var ((job,e),read) in SeedBatch.Ordered(ready.OrderByDescending(pair=>playing!=null&&pair.Job.Key.StartsWith(playing+"-",StringComparison.Ordinal)),
                pair=>known.ContainsKey(pair.Entry.Hash)||budget<=0?null:pair.Entry,ReadUrl,()=>Halted)){
                if(Halted)break;
                index++;
                if(!state.Pending.TryGetValue(job.Key,out var p)||state.Blocked.Contains(p.Series.Id)||state.Jobs.ContainsKey(job.Key))continue;
                var queued=known.GetValueOrDefault(e.Hash);
                try{
                    if(queued!=null){
                        if(!Path.TrimEndingDirectorySeparator(queued.save_path).Equals(job.Folder,StringComparison.OrdinalIgnoreCase))
                            throw new FolderConflictException();
                    }else{
                        if(budget<=0)return "剩余空间不足，已暂停添加任务。下载盘预留 20 GB。";
                        status($"处理 {index}/{ready.Count}   ·   {job.Name} 第 {e.Number} 集   ·   已新增 {added} 集");
                        var seed=(await read).Require();
                        if(Halted)break;
                        if(state.Blocked.Contains(p.Series.Id)||!state.Pending.ContainsKey(job.Key)||state.Jobs.ContainsKey(job.Key))continue;
                        if(queueOnly?.Invoke(job)==true){state.Choices[job.Key]=p;state.Pending.Remove(job.Key);state.Save();continue;}
                        if(!state.FolderFor(p.Series,Library).Equals(job.Folder,StringComparison.OrdinalIgnoreCase))
                            throw new FolderConflictException();
                        var actualSize=TorrentGuard.Inspect(seed,e.Hash).Size;
                        if(budget<actualSize)return "剩余空间不足，已暂停添加任务。下载盘预留 20 GB。";
                        string? external=null;
                        if(dispatch!=null){
                            Downloader.StoreSeed(e.Hash,seed);
                            Directory.CreateDirectory(job.Folder);
                            external=await dispatch(job,seed);
                        }
                        if(external==null)await client.Add(seed,job.Folder,e.Hash);
                        else state.ExternalJobs[e.Hash]=external;
                        budget-=actualSize;added++;
                    }
                }catch(Exception ex){errors++;Note($"{job.Name} 第 {e.Number} 集 · "+Explain(ex));continue;}
                state.Jobs[job.Key]=job;
                state.Pending.Remove(job.Key);state.Wait.Remove(job.Key);state.Choices.Remove(job.Key);
                state.Save();
                if(queued==null)Added?.Invoke(job);
            }
        }
        if(latest.Count==0)return "已连接，订阅里暂时没有符合画质和字幕要求的单集。";
        string paused=state.DownloadsPaused?"下载已暂停，":"";
        return $"{paused}已检查 {last.Count} 部，新增 {added} 集，待选 {state.Choices.Count} 集"+(errors>0?$"，{errors} 项失败，下轮重试。详见同步记录。":"。");
    }
}
