using System.Net.Http;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

partial class Desk {
    internal record Collection(string Title,string Hash,string Url,int Seeds,long Size){
        public override string ToString()=>$"{Seeds} 种   ·   {Size/(1L<<30):0.0} GiB   ·   {Title}";
    }
    internal static Collection[] Collections(byte[] data){
        using var stream=new MemoryStream(data);
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4<<20});
        var results=new List<Collection>();
        foreach(var item in XDocument.Load(reader).Descendants("item")){
            string Read(string key)=>item.Elements().FirstOrDefault(x=>x.Name.LocalName==key)?.Value.Trim()??"";
            string title=Read("title"),hash=Read("infoHash").ToLowerInvariant(),url=Read("link");
            if(title.Length>500||!Regex.IsMatch(title,@"(?i)1080")||Regex.IsMatch(title,@"(?i)2160|4320|1440|\b[48]k\b")||
                !IsBatch(title)||
                !Regex.IsMatch(hash,@"\A[a-f0-9]{40}\z")||!NyaaDownload(url))continue;
            long size=ParseSize(Read("size"));
            if(size<=0||size>16L<<30)continue;
            int.TryParse(Read("seeders"),out int seeds);
            results.Add(new(title,hash,url,seeds,size));
        }
        return results.DistinctBy(x=>x.Hash).OrderByDescending(x=>x.Seeds).ToArray();
    }
    internal static bool SafeDownloadName(string name)=>name.Length is >0 and <=80&&
        name.TrimEnd(' ','.')==name&&!name.StartsWith('.')&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&
        !Regex.IsMatch(name,@"(?i)^(?:con|prn|aux|nul|com\d|lpt\d)(?:\..*)?$");
    static bool EmptyTarget(string path){
        try{return !File.Exists(path)&&(!Directory.Exists(path)||!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)&&!Directory.EnumerateFileSystemEntries(path).Any());}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
    }
    void AddDownloadDialog()=>AddDownloadDialog(null);
    void AddDownloadDialog(string? initialFile){
        if(BlockedByPause())return;
        using var stop=new CancellationTokenSource();
        var token=stop.Token;
        using var f=Dialog("添加磁链",736,486);
        Say(f,"番名或磁链",24,17,98,36,true);
        var input=Put(f,new TextBox{PlaceholderText="粘贴磁链，或输入番名查合集",AccessibleName="磁链或番名",MaxLength=8192,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle},126,19,314,34);
        var label=Say(f,"保存到",24,353,75,33,true);
        var folderName=Put(f,new TextBox{PlaceholderText="自定义文件夹名称",AccessibleName="保存文件夹",MaxLength=80,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle},105,353,607,34);
        label.Visible=folderName.Visible=false;
        f.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.F){e.SuppressKeyPress=true;input.Focus();input.SelectAll();}};
        SoftButton searchButton=null!,local=null!,cancel=null!,next=null!;
        var list=Put(f,new ListBox{IntegralHeight=false,HorizontalScrollbar=true,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None},24,74,688,224);
        var files=Put(f,new CheckedListBox{CheckOnClick=true,Visible=false,IntegralHeight=false,HorizontalScrollbar=true,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None},24,74,688,224);
        list.VisibleChanged+=(_,_)=>{if(list.Visible)Glass.ScrollColors(f);};
        files.VisibleChanged+=(_,_)=>{if(files.Visible)Glass.ScrollColors(f);};
        var note=Say(f,"读取磁链后可选择剧集和保存目录",24,308,688,32);
        var auto=Put(f,new SwitchBox{Text="完成后匹配中文字幕",Checked=true,Visible=false},24,416,237,36);
        var external=Command(f,"外部下载…",24,416,140,()=>{
            var raw=input.Text.Trim();
            if(!raw.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||raw.Any(char.IsControl)||!TryMagnetHash(raw,out var key)){
                note.Text="请粘贴有效的磁链";return;
            }
            ClientDialog(f,[new ClientItem(MagnetName(raw,key),key)]);
        });
        var sites=Command(f,"资源站…",176,416,110,()=>SourceBrowser(f));
        CollectionFile[] entries=[];
        SoftButton toggle=null!;
        var missing=Command(f,"只选缺集",578,304,134,()=>SelectFiles(false));
        missing.Visible=false;
        void SelectFiles(bool all){
            bool check=!all||files.CheckedItems.Count!=files.Items.Count;
            files.BeginUpdate();
            try{
                for(int i=0;i<files.Items.Count;i++)
                    files.SetItemChecked(i,check&&(all||entries[i].Missing));
            }finally{files.EndUpdate();}
        }
        files.KeyDown+=(_,e)=>{
            if(e.Control&&e.KeyCode==Keys.A){
                e.SuppressKeyPress=true;
                if(files.CheckedItems.Count!=files.Items.Count)SelectFiles(true);
            }
        };
        void Preview(bool on){
            files.Visible=auto.Visible=label.Visible=folderName.Visible=on;
            toggle.Visible=on&&files.Items.Count>1;
            missing.Visible=on&&entries.Any(x=>x.Missing);
            note.Width=f.LogicalToDeviceUnits(missing.Visible?540:688);
            searchButton.BackColor=on?soft:aqua;
            searchButton.ForeColor=on?ink:Color.White;
            list.Visible=sites.Visible=external.Visible=!on;
        }
        byte[]? seed=null;
        string hash="";
        string[] paths=[];
        toggle=Command(f,"全选",273,416,100,()=>SelectFiles(true));
        toggle.Visible=false;
        next=Command(f,"查看选集",505,416,207,Next,true);
        cancel=Command(f,"取消",389,416,100,()=>{
            if(!files.Visible||list.Items.Count==0){f.Close();return;}
            Preview(false);
            next.Text="查看选集";next.Enabled=list.SelectedIndex>=0;cancel.Text="取消";
            note.Text=$"{list.Items.Count} 个合集   ·   1080p   ·   按做种数排序";
        });
        searchButton=Command(f,"搜索",452,17,100,()=>_=Search(null),true);
        local=Command(f,"打开种子",562,17,150,()=>{
            using var pick=new OpenFileDialog{Title="选择种子",Filter="BT 种子|*.torrent",RestoreDirectory=true};
            if(pick.ShowDialog(f)==DialogResult.OK)_=Search(null,pick.FileName);
        });
        next.Enabled=false;
        input.TextChanged+=(_,_)=>{
            searchButton.Text=input.Text.TrimStart().StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)?"解析":"搜索";
            if(files.Visible){Preview(false);next.Enabled=false;next.Text="查看选集";seed=null;note.Text="请重新解析";}
        };
        void Next(){
            if(!files.Visible){if(list.SelectedItem is Collection row)_=Search(row);return;}
            if(seed==null||files.CheckedItems.Count==0)return;
            var target=folderName.Text.Trim();
            if(!SafeDownloadName(target)){note.Text="请输入有效的文件夹名称";return;}
            if(!EmptyTarget(Path.Combine(Host.Root,target))){note.Text="目录已有内容，请换一个名称";return;}
            f.DialogResult=DialogResult.OK;
        }
        list.DoubleClick+=(_,_)=>{if(next.Enabled)Next();};
        list.SelectedIndexChanged+=(_,_)=>{if(!files.Visible)next.Enabled=list.SelectedIndex>=0;};
        input.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(searchButton.Enabled)_=Search(null);}};
        files.ItemCheck+=(_,e)=>{
            int n=files.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1);
            toggle.Text=n==files.Items.Count?"取消全选":"全选";
            next.Text=n==0?"选择剧集":$"添加下载  ·  {n} 集";next.Enabled=n>0;
        };
        async Task Search(Collection? row,string? file=null){
            string query=input.Text.Trim();
            if(row==null&&file==null&&query.Length==0){input.Focus();return;}
            next.Enabled=input.Enabled=external.Enabled=list.Enabled=local.Enabled=searchButton.Enabled=false;
            Preview(false);next.Text="查看选集";cancel.Text="取消";
            note.Text="正在读取…";
            try{
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                bool magnet=row==null&&file==null&&query.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase);
                timeout.CancelAfter(TimeSpan.FromSeconds(magnet?50:14));
                if(magnet){
                    if(!query.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||query.Any(char.IsControl)||!TryMagnetHash(query,out var key)){note.Text="请检查磁链格式";return;}
                    note.Text="正在读取文件列表…";
                    list.Items.Clear();
                    seed=await client.PreviewMagnet(key,Host.Root,timeout.Token);
                }else if(row==null&&file==null){
                    if(query.Length>110){note.Text="请检查番名或磁链";return;}
                    list.Items.Clear();
                    var rss=await PublicFeeds.Get(NyaaUrl(query),timeout.Token);
                    var rows=await Task.Run(()=>Collections(rss),timeout.Token);
                    token.ThrowIfCancellationRequested();
                    list.Items.AddRange(rows);
                    if(rows.Length>0)list.SelectedIndex=0;
                    note.Text=rows.Length==0?"未找到合适的合集，试试外文名或打开本地种子。":$"{rows.Length} 个合集   ·   1080p   ·   按做种数排序";
                    return;
                }
                if(file!=null&&new FileInfo(file).Length>6<<20)throw new InvalidDataException();
                if(!magnet)seed=file==null?await DirectHttp.GetByteArrayAsync(row!.Url,timeout.Token):await File.ReadAllBytesAsync(file,timeout.Token);
                var batch=await Task.Run(()=>TorrentGuard.Local(seed!),timeout.Token);
                if(row!=null&&batch.Hash!=row.Hash)throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                hash=batch.Hash;
                paths=batch.Files.Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v").Order(StringComparer.OrdinalIgnoreCase).ToArray();
                if(paths.Length==0)throw new InvalidDataException();
                entries=CollectionFiles(paths,state.Jobs.Values);
                files.Items.Clear();files.Items.AddRange(entries.Select(x=>x.Label).ToArray());
                Preview(true);
                var stem=paths[0].Contains('/')?paths[0].Split('/')[0]:Path.GetFileNameWithoutExtension(paths[0]);
                var suggested=Feed.FolderName(stem);
                if(suggested.Length>70)suggested=suggested[..70];
                if(!SafeDownloadName(suggested))suggested="下载_"+hash[..8];
                if(!EmptyTarget(Path.Combine(Host.Root,suggested)))suggested+="_"+hash[..8];
                folderName.Text=suggested;
                if(entries is [{Missing:true}])files.SetItemChecked(0,true);
                cancel.Text=list.Items.Count>0?"返回":"取消";
                toggle.Text="全选";next.Text=files.CheckedItems.Count==1?"开始下载":"选择剧集";
                note.Text=$"{paths.Length} 个视频 · 可选缺集 {entries.Count(x=>x.Missing)} · 全选含已有、特典和手选项";
            }catch(InvalidOperationException ex){if(!token.IsCancellationRequested)note.Text=ex.Message;}
            catch(Exception ex)when(ex is HttpRequestException or IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or XmlException or OperationCanceledException){
                if(!token.IsCancellationRequested)note.Text="读取失败，请检查网络、种子格式和大小限制。";
            }finally{
                if(!token.IsCancellationRequested){input.Enabled=external.Enabled=list.Enabled=local.Enabled=searchButton.Enabled=true;next.Enabled=files.Visible?files.CheckedItems.Count>0:list.SelectedIndex>=0;}
            }
        }
        f.FormClosing+=(_,_)=>stop.Cancel();
        ScaleDialog(f);
        if(initialFile!=null)f.Shown+=(_,_)=>_=Search(null,initialFile);
        if(f.ShowDialog(this)!=DialogResult.OK||seed==null||BlockedByPause())return;
        var selected=files.CheckedIndices.Cast<int>().Select(i=>paths[i]).ToArray();
        bool chinese=auto.Checked;
        string name=folderName.Text.Trim();
        _=Work(async()=>{
            if(tasks.ContainsKey(hash)||state.Jobs.Values.Any(j=>j.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase))||state.ExternalJobs.ContainsKey(hash)){
                status.Text="该合集已添加。";return;
            }
            string folder=Path.Combine(Host.Root,name);
            if(Directory.Exists(folder)&&(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)||Directory.EnumerateFileSystemEntries(folder).Any())){status.Text="合集目录已存在，请先检查文件。";return;}

            string id=(2000000000L+Convert.ToUInt32(hash[..7],16)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            while(state.Jobs.Keys.Any(k=>k.StartsWith(id+"-",StringComparison.Ordinal)))id=(long.Parse(id)+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string key=id+"-1";
            await client.AddSelection(seed,folder,hash,selected);
            state.Jobs.Add(key,new Job(key,name,1,$"{name} · {selected.Length} 集",hash,folder,Origin:JobOrigin.ManualMagnet,MatchChinese:chinese));
            if(Paused)prefs.Resume.Add(hash);
            state.Save();prefs.Save();
            if(!Paused)await client.Start(hash);
            tasks=(await client.List()).ToDictionary(x=>x.hash);
            status.Text=$"已添加 {selected.Length} 集"+(Paused?" · 已暂停":"");
        });
    }
}
