using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

partial class Desk {
    const string Dmhy="https://share.dmhy.org/";
    internal static bool TryMagnetHash(string text,out string hash){
        hash="";if(string.IsNullOrWhiteSpace(text))return false;
        var m=Regex.Match(text.Trim(),@"[?&]xt=urn:btih:([0-9A-Za-z]{32,40})(?:&|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!m.Success)return false;
        string v=m.Groups[1].Value;
        if(v.Length==40){
            if(!v.All(Uri.IsHexDigit))return false;
            hash=v.ToLowerInvariant();return true;
        }
        if(v.Length!=32)return false;
        const string alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits=new StringBuilder(160);
        foreach(char c in v.ToUpperInvariant()){
            int d=alphabet.IndexOf(c);if(d<0)return false;
            bits.Append(Convert.ToString(d,2).PadLeft(5,'0'));
        }
        if(bits.Length!=160)return false;
        var bytes=new byte[20];
        for(int i=0;i<20;i++)bytes[i]=Convert.ToByte(bits.ToString(i*8,8),2);
        hash=Convert.ToHexString(bytes).ToLowerInvariant();return true;
    }
    static string MagnetName(string magnet,string hash){
        var m=Regex.Match(magnet,@"[?&]dn=([^&]+)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        string name="";
        if(m.Success)try{name=Uri.UnescapeDataString(m.Groups[1].Value.Replace('+',' ')).Trim();}catch(UriFormatException){}
        if(name.Length>80)name=name.Substring(0,80);
        return name.Length>0?name:"手动下载 "+hash[..8];
    }
    void OpenDmhy()=>Open(Dmhy);
    void OpenDownloadFolder(string? path=null){
        try{
            path??=Host.Root;Directory.CreateDirectory(path);Open(path);status.Text="已打开下载目录："+path;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){status.Text="无法打开下载目录："+ex.Message;}
    }
    bool PickDownloadFolder(IWin32Window owner,out string chosen){
        chosen="";
        using var pick=new FolderBrowserDialog{Description="选择番剧下载目录，实际保存在 Anime 子文件夹中",ShowNewFolderButton=true};
        try{if(Directory.Exists(Host.Root))pick.SelectedPath=Host.Root;else if(Directory.Exists(Path.GetDirectoryName(Host.Root)))pick.SelectedPath=Path.GetDirectoryName(Host.Root);}catch(ArgumentException){}
        if(pick.ShowDialog(owner)!=DialogResult.OK)return false;
        chosen=String.Equals(Path.GetFileName(pick.SelectedPath),"Anime",StringComparison.OrdinalIgnoreCase)?pick.SelectedPath:Path.Combine(pick.SelectedPath,"Anime");return true;
    }
    void ChangeDownloadFolder(){
        if(!PickDownloadFolder(this,out string chosen))return;
        try{Host.SetRoot(chosen);status.Text="下载路径已改为："+Host.Root;}
        catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){MessageBox.Show(this,"下载路径未修改："+ex.Message,"米库追番",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    void OpenFolderMenu(){
        var menu=new TrayStrip();
        menu.Items.Add("打开下载目录",null,(_,_)=>OpenDownloadFolder());
        menu.Items.Add("修改下载路径…",null,(_,_)=>ChangeDownloadFolder());
        menu.Items.Add("扫描已有番剧",null,(_,_)=>_=ScanLocalAnime());
        menu.Closed+=(_,_)=>BeginInvoke((Action)menu.Dispose);
        menu.Show(Cursor.Position);
    }
    internal static bool IsFolderCard(string id)=>id.Length==12&&id.StartsWith("1",StringComparison.Ordinal);
    volatile bool scanning;
    internal static List<(string Folder,string Name,string Relative,int Episode)> LocalVideos(string root){
        var results=new List<(string,string,string,int)>();
        var options=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System};
        void Visit(string dir,string top,int depth){
            if(depth>12||File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))return;
            int index=0;
            foreach(string path in Directory.EnumerateFiles(dir,"*",options).Where(IsVideo).Order(StringComparer.OrdinalIgnoreCase)){
                var file=new FileInfo(path);
                if(!file.Exists||file.Length==0||file.Name.StartsWith('.'))continue;
                // Whitespace before the number only counts at the end of the stem
                // or before a bracket/edition tag, so "Mob Psycho 100 01" and
                // "Anime 10bit 05" keep the episode number instead of a prefix or
                // an unrelated count. Plain "Title 01" and "Title 01 [1080p]" now
                // resolve from the file name rather than from directory order.
                var match=Regex.Match(Path.GetFileNameWithoutExtension(path),@"(?:\[\s*|(?:S\d{1,2})?EP?|第|\s-\s|^|\s(?=\d{1,3}(?:\s*[\[\(【（]|\s*$)))(\d{1,3})(?:\]|集|话|v\d+|\b)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                index++;
                int ep=match.Success&&int.TryParse(match.Groups[1].Value,out var n)&&n>0?n:index;
                results.Add((top,top==root?"本地视频":Path.GetFileName(top),Path.GetRelativePath(top,path),ep));
            }
            foreach(var child in Directory.EnumerateDirectories(dir,"*",options).Order(StringComparer.OrdinalIgnoreCase)){
                if(Path.GetFileName(child).StartsWith('.'))continue;
                try{Visit(child,depth==0?child:top,depth+1);}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            }
        }
        Visit(root,root,0);
        return results;
    }
    async Task ScanLocalAnime(){
        if(scanning||working||busy)return;
        scanning=true;
        try{
            status.Text="正在扫描下载目录…";
            string root=Host.Root;
            var snapshot=state.Jobs.Values.ToArray();
            IEnumerable<Job> Backups()=>state.EditionBackups.Values.Concat(state.DirectSwitches.Values.Concat(state.PastTrials)
                .SelectMany(x=>new[]{x.OldJob,x.NewJob}));
            var backups=Backups().ToArray();
            var registered=snapshot.Concat(backups).DistinctBy(j=>j.Hash,StringComparer.OrdinalIgnoreCase).ToArray();
            var known=tasks.Keys.ToHashSet();
            var result=await Task.Run(async ()=>{
                bool online=known.Count>0&&Downloader.Running();
                var found=LocalVideos(root);
                var skip=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var unknown=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var j in registered){
                    if(j.Local){skip.Add(Path.GetFullPath(Path.Combine(j.Folder,j.FileName)));continue;}
                    try{
                        var cached=Downloader.Cache(j.Hash);
                        string[] files=File.Exists(cached)&&new FileInfo(cached).Length<=6<<20
                            ?TorrentGuard.Inspect(await File.ReadAllBytesAsync(cached),j.Hash).Files
                            :online&&known.Contains(j.Hash)?await client.Files(j.Hash):[];
                        if(files.Length==0)unknown.Add(HostPath(j.Folder));
                        foreach(var file in files)skip.Add(Path.GetFullPath(Path.Combine(j.Folder,file)));
                    }catch(Exception ex)when(ex is not OutOfMemoryException){unknown.Add(HostPath(j.Folder));}
                }
                static string HostPath(string p)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))+Path.DirectorySeparatorChar;
                var before=snapshot.ToDictionary(j=>j.Key);
                var updated=new Dictionary<string,Job>(before);
                var usedIds=before.Keys.Select(IdOf).ToHashSet();
                var mapped=before.Values.Where(j=>j.Local&&IsFolderCard(IdOf(j.Key))).GroupBy(j=>HostPath(j.Folder),StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
                long nextId=100000000000;
                foreach(var folder in found.GroupBy(v=>v.Folder,StringComparer.OrdinalIgnoreCase)){
                    // Files from another client belong to their directory, never to a same-named subscription.
                    var existing=mapped.GetValueOrDefault(HostPath(folder.Key));
                    string id;
                    if(existing!=null)id=IdOf(existing.Key);
                    else{
                        while(usedIds.Contains(nextId.ToString(CultureInfo.InvariantCulture)))nextId++;
                        id=nextId.ToString(CultureInfo.InvariantCulture);
                    }
                    usedIds.Add(id);
                    string shown=existing?.Name??folder.First().Name;
                    foreach(var v in folder){
                        string full=Path.GetFullPath(Path.Combine(v.Folder,v.Relative));
                        if(!skip.Add(full)||unknown.Any(p=>full.StartsWith(p,StringComparison.OrdinalIgnoreCase)))continue;
                        string hash=Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(full)));
                        string key=id+"-"+v.Episode;
                        for(int i=2;updated.ContainsKey(key);i++)key=id+"-"+v.Episode+"-"+i;
                        updated.Add(key,new Job(key,shown,v.Episode,v.Relative,hash,v.Folder,Local:true,FileName:v.Relative));
                    }
                }
                return updated;
            }).ConfigureAwait(false);
            if(IsDisposed||Disposing)return;
            await InvokeAsync(()=>{
                if(root!=Host.Root||!snapshot.SequenceEqual(state.Jobs.Values)||!backups.SequenceEqual(Backups())){
                    status.Text="任务有变化，请重新扫描";return;
                }
                var before=state.Jobs;
                int added=result.Count-before.Count;
                if(added>0){
                    state.Jobs=result;
                    try{state.Save();}catch{state.Jobs=before;throw;}
                    if(library){
                        shelfDay=-1;MarkDay();
                        if(shelfSeason!=0)SelectSeason(0);
                        search.Clear();
                    }
                }
                // A second scan can also restore a stale/filtered card view.
                Render();
                status.Text=added>0?$"已导入 {added} 集":"没有新视频";
            });
        }catch(Exception ex)when(ex is not OutOfMemoryException){
            if(IsDisposed||Disposing)return;
            if(testing)throw;
            Sync.Note("扫描 · "+ex.GetType().Name+" · "+ex.TargetSite?.Name);
            try{await InvokeAsync(()=>{status.Text="扫描中断，已有记录保留";});}catch(InvalidOperationException)when(IsDisposed||Disposing){}
        }
        finally{scanning=false;}
    }
}
