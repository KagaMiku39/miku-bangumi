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
                !Regex.IsMatch(title,@"(?i)batch|complete|season|\bS\d+\b|\d+\s*[-~]\s*\d+|合集|全集|全\d+話")||
                !Regex.IsMatch(hash,@"\A[a-f0-9]{40}\z")||!Regex.IsMatch(url,@"\Ahttps://nyaa\.si/download/[0-9]+\.torrent\z"))continue;
            long size=ParseSize(Read("size"));
            if(size<=0||size>16L<<30)continue;
            int.TryParse(Read("seeders"),out int seeds);
            results.Add(new(title,hash,url,seeds,size));
        }
        return results.DistinctBy(x=>x.Hash).OrderByDescending(x=>x.Seeds).ToArray();
    }
    void CollectionDialog(){
        using var stop=new CancellationTokenSource();
        var token=stop.Token;
        using var f=Dialog("合集选集",736,478);
        var input=new TextBox{PlaceholderText="番名或外文名",MaxLength=110};
        Put(f,new SearchField(input),24,17,416,36);
        f.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.F){e.SuppressKeyPress=true;input.Focus();input.SelectAll();}};
        SoftButton searchButton=null!,local=null!,cancel=null!,next=null!;
        var list=Put(f,new ListBox{IntegralHeight=false,HorizontalScrollbar=true,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None},24,74,688,264);
        var files=Put(f,new CheckedListBox{CheckOnClick=true,Visible=false,IntegralHeight=false,HorizontalScrollbar=true,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None},24,74,688,264);
        list.VisibleChanged+=(_,_)=>{if(list.Visible)Glass.ScrollColors(f);};
        files.VisibleChanged+=(_,_)=>{if(files.Visible)Glass.ScrollColors(f);};
        var note=Say(f,"Nyaa   ·   1080p   ·   单个合集不超过 16 GiB",24,345,688,32);
        var auto=Put(f,new SwitchBox{Text="完成后匹配中文字幕",Checked=true,Visible=false},24,403,237,36);
        byte[]? seed=null;
        string hash="";
        string[] paths=[];
        var toggle=Command(f,"全选",273,403,100,()=>{
            bool check=files.CheckedItems.Count!=files.Items.Count;
            files.BeginUpdate();
            try{for(int i=0;i<files.Items.Count;i++)files.SetItemChecked(i,check);}
            finally{files.EndUpdate();}
        });
        toggle.Visible=false;
        next=Command(f,"查看选集",505,403,207,Next,true);
        cancel=Command(f,"取消",389,403,100,()=>{
            if(!files.Visible||list.Items.Count==0){f.Close();return;}
            files.Visible=toggle.Visible=auto.Visible=false;list.Visible=true;
            next.Text="查看选集";next.Enabled=list.SelectedIndex>=0;cancel.Text="取消";
            note.Text=$"{list.Items.Count} 个合集   ·   1080p   ·   按做种数排序";
        });
        searchButton=Command(f,"搜索",452,17,100,()=>_=Search(null),true);
        local=Command(f,"打开种子",562,17,150,()=>{
            using var pick=new OpenFileDialog{Title="选择合集",Filter="BT 种子|*.torrent",RestoreDirectory=true};
            if(pick.ShowDialog(f)==DialogResult.OK)_=Search(null,pick.FileName);
        });
        next.Enabled=false;
        void Next(){
            if(!files.Visible){if(list.SelectedItem is Collection row)_=Search(row);return;}
            if(seed==null||files.CheckedItems.Count==0)return;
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
            next.Enabled=list.Enabled=local.Enabled=searchButton.Enabled=false;
            files.Visible=toggle.Visible=auto.Visible=false;list.Visible=true;next.Text="查看选集";cancel.Text="取消";
            note.Text="正在读取…";
            try{
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(14));
                if(row==null&&file==null){
                    list.Items.Clear();
                    var rss=await DirectHttp.GetByteArrayAsync("https://nyaa.si/?page=rss&q="+Uri.EscapeDataString(query)+"&c=1_0&f=0",timeout.Token);
                    var rows=await Task.Run(()=>Collections(rss),timeout.Token);
                    token.ThrowIfCancellationRequested();
                    list.Items.AddRange(rows);
                    if(rows.Length>0)list.SelectedIndex=0;
                    note.Text=rows.Length==0?"未找到合适的合集，试试外文名或打开本地种子。":$"{rows.Length} 个合集   ·   1080p   ·   按做种数排序";
                    return;
                }
                if(file!=null&&new FileInfo(file).Length>6<<20)throw new InvalidDataException();
                seed=file==null?await DirectHttp.GetByteArrayAsync(row!.Url,timeout.Token):await File.ReadAllBytesAsync(file,timeout.Token);
                var batch=await Task.Run(()=>TorrentGuard.Local(seed),timeout.Token);
                if(row!=null&&batch.Hash!=row.Hash)throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                hash=batch.Hash;
                paths=batch.Files.Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v").Order(StringComparer.OrdinalIgnoreCase).ToArray();
                if(paths.Length==0)throw new InvalidDataException();
                files.Items.Clear();files.Items.AddRange(paths.Select(x=>x[(x.IndexOf('/')+1)..]).ToArray());
                list.Visible=false;files.Visible=auto.Visible=toggle.Visible=true;
                cancel.Text=list.Items.Count>0?"返回":"取消";
                toggle.Text="全选";next.Text="选择剧集";note.Text=$"{paths.Length} 个视频   ·   所选剧集合并为一项任务";
            }catch(Exception ex)when(ex is HttpRequestException or IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or XmlException or OperationCanceledException){
                if(!token.IsCancellationRequested)note.Text="读取失败，请检查网络、种子格式和大小限制。";
            }finally{
                if(!token.IsCancellationRequested){list.Enabled=local.Enabled=searchButton.Enabled=true;next.Enabled=!files.Visible&&list.SelectedIndex>=0;}
            }
        }
        f.FormClosing+=(_,_)=>stop.Cancel();
        ScaleDialog(f);
        if(f.ShowDialog(this)!=DialogResult.OK||seed==null)return;
        var selected=files.CheckedIndices.Cast<int>().Select(i=>paths[i]).ToArray();
        bool chinese=auto.Checked;
        _=Work(async()=>{
            if(tasks.ContainsKey(hash)||state.Jobs.Values.Any(j=>j.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase))||state.ExternalJobs.ContainsKey(hash)){
                status.Text="该合集已添加。";return;
            }
            string folder=Path.Combine(Host.Root,"合集_"+hash[..12]);
            if(Directory.Exists(folder)&&(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)||Directory.EnumerateFileSystemEntries(folder).Any())){status.Text="合集目录已存在，请先检查文件。";return;}
            var name=selected[0].Split('/')[0];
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
