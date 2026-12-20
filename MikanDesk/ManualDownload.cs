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
    async Task ScanLocalAnime(){
        status.Text="正在扫描下载目录…";
        string root=Host.Root;
        var found=await Task.Run(()=>{
            Directory.CreateDirectory(root);
            var videos=new List<(string Folder,string Name,string Relative,int Episode)>();
            foreach(var dir in Directory.EnumerateDirectories(root).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                string name=Path.GetFileName(dir);
                if(name.StartsWith(".",StringComparison.Ordinal))continue;
                var attr=File.GetAttributes(dir);if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)continue;
                int index=0;
                foreach(var file in Directory.EnumerateFiles(dir).Where(f=>Path.GetExtension(f).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v").OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                    var a=File.GetAttributes(file);if((a&FileAttributes.ReparsePoint)!=0)continue;
                    string title=Path.GetFileName(file);index++;
                    var m=Regex.Match(title,@"(?:\[|\bE|\bEP|第|\s-\s)\s*([0-9]{1,3})(?:\]|集|话|v[0-9]|\b)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                    int ep=m.Success&&int.TryParse(m.Groups[1].Value,out int n)?n:index;
                    videos.Add((dir,name,title,ep));
                }
            }
            return videos;
        });
        int added=0;
        // Local entries are only a cache of files found on disk. Rebuild them as
        // one card per folder so a re-scan also repairs the earlier per-file bug.
        foreach(string key in state.Jobs.Where(kv=>kv.Value.Local).Select(kv=>kv.Key).ToArray())state.Jobs.Remove(key);
        var managed=new HashSet<string>(state.Jobs.Values.Where(j=>!j.Local).Select(j=>Path.GetFullPath(j.Folder)),StringComparer.OrdinalIgnoreCase);
        var usedIds=state.Jobs.Keys.Select(k=>k.Split('-')[0]).ToHashSet(StringComparer.Ordinal);
        long nextId=100000000000;
        foreach(var folder in found.GroupBy(v=>v.Folder)){
            if(managed.Contains(Path.GetFullPath(folder.Key)))continue;
            var resolved=YucFeed.ResolveLocalFolder(folder.First().Name);
            string id;
            if(resolved is {} hit&&!usedIds.Contains(hit.Id))id=hit.Id;
            else{
                while(usedIds.Contains(nextId.ToString(CultureInfo.InvariantCulture)))nextId++;
                id=nextId.ToString(CultureInfo.InvariantCulture);
            }
            usedIds.Add(id);
            string shown=resolved?.Name??folder.First().Name;
            int seq=0;
            foreach(var v in folder.OrderBy(x=>x.Relative,StringComparer.OrdinalIgnoreCase)){
                string full=Path.GetFullPath(Path.Combine(v.Folder,v.Relative));
                string hash=Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(full))).ToLowerInvariant();
                seq++;
                string key=id+"-"+v.Episode;while(state.Jobs.ContainsKey(key))key=id+"-"+v.Episode+"-"+seq;
                state.Jobs.Add(key,new Job(key,shown,v.Episode,v.Relative,hash,v.Folder,Local:true,FileName:v.Relative));
                added++;
            }
        }
        if(added>0)state.Save();
        Render();Stats();if(library)UpdateShelf();
        status.Text=added>0?$"已扫描并导入 {added} 集本地番剧，可在番剧库播放。":found.Count>0?"下载目录中的本地番剧都已导入。":"下载目录里没有找到可导入的视频。";
    }
    void AddDownloadDialog(){
        using var f=Dialog("添加下载",620,222);
        var input=Put(f,new TextBox{BorderStyle=BorderStyle.FixedSingle,PlaceholderText="粘贴磁力链接  magnet:?xt=urn:btih:…"},24,24,572,36);
        var error=Say(f,"",24,70,572,27);error.ForeColor=pink;
        var chinese=Put(f,new SwitchBox{Text="完成后匹配中文字幕",Checked=true},24,99,375,32);
        Tip(chinese,"仅内置下载。跨版本需通过时间轴核对，已有外挂不会覆盖。");
        Command(f,"资源站…",24,154,116,()=>SourceBrowser(f));
        Command(f,"外部下载…",152,154,135,()=>{
            string raw=input.Text.Trim();
            if(!raw.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||!TryMagnetHash(raw,out var key)){
                error.Text="请先粘贴有效的磁链";input.Focus();return;
            }
            ClientDialog(f,[new ClientItem(MagnetName(raw,key),key)]);
        });
        Command(f,"取消",392,154,88,f.Close);
        string magnet="",hash="";
        Command(f,"内置下载",488,154,108,()=>{
            magnet=input.Text.Trim();
            if(!TryMagnetHash(magnet,out hash)){error.Text="请粘贴有效的磁力链接（magnet:?xt=urn:btih:…）";input.Focus();return;}
            f.DialogResult=DialogResult.OK;f.Close();
        },true);
        ScaleDialog(f);
        input.SelectAll();input.Focus();
        if(testing)f.Opacity=0;
        if(f.ShowDialog(this)==DialogResult.OK)_=AddManualMagnet(magnet,hash,chinese.Checked);
    }
    async Task AddManualMagnet(string magnet,string hash,bool matchChinese=false){
        await Work(async()=>{
            if(state.ExternalJobs.ContainsKey(hash))throw new InvalidOperationException("提示：该任务已交给扩展下载器。");
            if(state.Jobs.Values.Any(j=>string.Equals(j.Hash,hash,StringComparison.OrdinalIgnoreCase))||tasks.ContainsKey(hash)){
                status.Text="该磁力任务已经存在。";return;
            }
            status.Text="正在添加磁力下载…";
            string name=MagnetName(magnet,hash);
            string candidate=Path.Combine(Host.Root,"手动下载_"+hash[..8]);
            if(!Directory.Exists(candidate)||!Directory.EnumerateFileSystemEntries(candidate).Any()){
                Directory.CreateDirectory(candidate);
                await client.AddMagnet(magnet,candidate,hash,Paused);
                Transfer? found=null;
                for(int i=0;i<20;i++){
                    await Task.Delay(300);
                    tasks=(await client.List()).ToDictionary(t=>t.hash,StringComparer.OrdinalIgnoreCase);
                    if(tasks.TryGetValue(hash,out var t)){found=t;if(!string.IsNullOrWhiteSpace(t.name)&&!t.name.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)){name=t.name;break;}}
                }
                string id=((1000000000+(Convert.ToUInt32(hash[..7],16)%900000000))).ToString(CultureInfo.InvariantCulture);
                while(state.Jobs.Keys.Any(k=>k.StartsWith(id+"-",StringComparison.Ordinal)))id=(long.Parse(id)+1).ToString(CultureInfo.InvariantCulture);
                string key=id+"-1";
                var j=new Job(key,name,1,name,hash,candidate,Origin:JobOrigin.ManualMagnet,MatchChinese:matchChinese);
                state.Jobs.Add(key,j);
                if(Paused)prefs.Resume.Add(hash);
                state.Save();prefs.Save();
                status.Text="已添加磁链下载："+name+(Paused?"（全局暂停中，继续下载时开始）":"");
            }else{
                // An existing non-empty folder is never overwritten or reused for a guess.
                status.Text="下载目录已有同名内容，请先清理：手动下载_"+hash[..8];
            }
        });
    }
}
