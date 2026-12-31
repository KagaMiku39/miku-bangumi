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
    enum TargetState { Available, Occupied, Link, Inaccessible }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path,uint access,uint share,
        IntPtr security,uint disposition,uint flags,IntPtr template);
    static TargetState CheckTarget(string path){
        // Ask Windows for creation rights without creating a probe file or following a junction.
        const uint addFile=2,addDirectory=4,shareAll=7,openExisting=3,backupSemantics=0x02000000,openReparsePoint=0x00200000;
        static TargetState Access(string directory,uint rights){
            using var handle=CreateFileW(directory,rights,shareAll,IntPtr.Zero,openExisting,backupSemantics|openReparsePoint,IntPtr.Zero);
            return handle.IsInvalid?TargetState.Inaccessible:TargetState.Available;
        }
        try{
            var parent=Path.GetDirectoryName(path);
            if(parent==null)return TargetState.Inaccessible;
            if(File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint))return TargetState.Link;
            FileAttributes attributes;
            try{attributes=File.GetAttributes(path);}
            catch(FileNotFoundException){return Access(parent,addFile|addDirectory);}
            if(attributes.HasFlag(FileAttributes.ReparsePoint))return TargetState.Link;
            if(!attributes.HasFlag(FileAttributes.Directory)||Directory.EnumerateFileSystemEntries(path).Any())return TargetState.Occupied;
            return Access(path,addFile|addDirectory);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return TargetState.Inaccessible;}
    }
    static bool EmptyTarget(string path){
        // Automatic extras can have multiple missing parent directories.
        try{return !File.Exists(path)&&(!Directory.Exists(path)||!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)&&!Directory.EnumerateFileSystemEntries(path).Any());}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
    }
    bool CollectionAdded(string hash)=>tasks.Keys.Concat(state.ExternalJobs.Keys)
        .Concat(state.Jobs.Values.Select(j=>j.Hash)).Contains(hash,StringComparer.OrdinalIgnoreCase);
    const string AddedMessage="该资源已添加，不会重复下载或更改原任务。";
    void AddDownloadDialog()=>AddDownloadDialog(null);
    void AddDownloadDialog(string? initialFile)=>ChooseCollection(initialFile,
        (url,token)=>PublicFeeds.Get(url,token),(url,token)=>DirectHttp.GetByteArrayAsync(url,token),AddCollection);
    void ChooseCollection(string? initialFile,Func<string,CancellationToken,Task<byte[]>> feed,
        Func<string,CancellationToken,Task<byte[]>> torrent,Action<byte[],string,string[],bool,string> add){
        if(BlockedByPause())return;
        using var stop=new CancellationTokenSource();
        var token=stop.Token;
        using var f=Dialog("添加磁链",736,486);
        Say(f,"番名或磁链",24,17,96,36,true);
        var queryField=Put(f,new CollectionField("磁链或番名","粘贴磁链，或输入番名查合集",8192),120,13,346,44);
        var input=queryField.Edit;
        var label=Say(f,"保存到",24,358,75,36,true);
        var targetField=Put(f,new CollectionField("保存文件夹","自定义文件夹名称",80),106,354,606,44);
        var folderName=targetField.Edit;
        label.Visible=targetField.Visible=false;
        f.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.F){e.SuppressKeyPress=true;input.Focus();input.SelectAll();}};
        SoftButton searchButton=null!,local=null!,cancel=null!,next=null!;
        var list=CollectionTable(f,false);
        CollectionFile[] entries=[];
        var files=CollectionTable(f,true);
        var note=Say(f,"读取磁链后可选择剧集和保存目录",24,304,688,36);
        var normalFont=note.Font;
        var detail=Say(f,"",24,354,688,44);
        detail.Visible=false;
        var allowExisting=Put(f,new SwitchBox{Text="仍下载已有集",Visible=false},345,304,222,36);
        bool duplicate=false;
        bool invalidFolder=false;
        void Invalid(CollectionField field,string message,bool retry=false){
            if(field==targetField&&!retry){invalidFolder=true;next.Enabled=false;}
            note.Text=message;note.ForeColor=Night?Color.Salmon:DangerB;field.Error();
        }
        void ResetNotice(){
            if(note.ForeColor==muted)return;
            queryField.ClearError();targetField.ClearError();
            note.ForeColor=muted;note.Text="";
        }
        folderName.TextChanged+=(_,_)=>{
            if(invalidFolder){
                invalidFolder=false;
                if(files.Visible)next.Enabled=CanSubmit();
            }
            ResetNotice();
        };
        input.TextChanged+=(_,_)=>ResetNotice();
        var auto=Put(f,new SwitchBox{Text="完成后匹配中文字幕",Checked=true,Visible=false},24,426,237,36);
        var external=Command(f,"外部下载…",24,426,140,()=>{
            ResetNotice();
            var raw=input.Text.Trim();
            if(!raw.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||raw.Any(char.IsControl)||!TryMagnetHash(raw,out var key)){
                Invalid(queryField,"请粘贴有效的磁链");return;
            }
            if(CollectionAdded(key)){note.Text=AddedMessage;return;}
            ClientDialog(f,[new ClientItem(MagnetName(raw,key),key)]);
        });
        var sites=Command(f,"资源站…",176,426,110,()=>SourceBrowser(f));
        SoftButton toggle=null!;
        var missing=Command(f,"只选缺集",578,304,134,()=>SelectFiles(false));
        missing.Visible=false;
        bool bulk=false;
        void SelectFiles(bool all){
            if(duplicate)return;
            bool check=!all||files.CheckedItems.Count!=files.Items.Count;
            bulk=true;files.BeginUpdate();
            try{
                for(int i=0;i<files.Items.Count;i++)
                    files.Items[i].Checked=check&&(all||entries[i].Missing);
            }finally{files.EndUpdate();bulk=false;UpdateCount(files.CheckedItems.Count);}
        }
        files.KeyDown+=(_,e)=>{
            if(e.Control&&e.KeyCode==Keys.A){
                e.SuppressKeyPress=true;
                if(files.CheckedItems.Count!=files.Items.Count)SelectFiles(true);
            }
        };
        void Preview(bool on){
            invalidFolder=false;
            ResetNotice();
            if(!on){
                duplicate=false;
                allowExisting.Visible=false;
                allowExisting.Checked=false;
            }
            files.Visible=on;
            detail.Visible=on&&duplicate;
            auto.Visible=label.Visible=targetField.Visible=on&&!duplicate;
            next.Visible=!duplicate;
            cancel.Left=f.LogicalToDeviceUnits(duplicate?612:389);
            note.Font=duplicate?label.Font:normalFont;
            toggle.Visible=on&&!duplicate&&files.Items.Count>1;
            missing.Visible=on&&!duplicate&&entries.Any(x=>x.Missing);
            note.Width=f.LogicalToDeviceUnits(missing.Visible?540:688);
            searchButton.BackColor=on?soft:aqua;
            searchButton.ForeColor=on?ink:Color.White;
            list.Visible=sites.Visible=external.Visible=!on;
        }
        byte[]? seed=null;
        string hash="";
        string[] paths=[];
        toggle=Command(f,"全选",273,426,100,()=>SelectFiles(true));
        toggle.Visible=false;
        next=Command(f,"查看选集",505,426,207,Next,true);
        cancel=Command(f,"取消",389,426,100,()=>{
            if(!files.Visible||list.Items.Count==0){f.Close();return;}
            Preview(false);
            next.Text="查看选集";next.Enabled=list.SelectedItems.Count>0;cancel.Text="取消";
            note.Text=$"{list.Items.Count} 个合集   ·   1080p   ·   按做种数排序";
        });
        searchButton=Command(f,"搜索",476,17,94,()=>_=Search(null),true);
        local=Command(f,"打开种子",582,17,130,()=>{
            using var pick=new OpenFileDialog{Title="选择种子",Filter="BT 种子|*.torrent",RestoreDirectory=true};
            if(pick.ShowDialog(f)==DialogResult.OK)_=Search(null,pick.FileName);
        });
        queryField.TabIndex=0;searchButton.TabIndex=1;local.TabIndex=2;
        list.TabIndex=files.TabIndex=3;missing.TabIndex=4;targetField.TabIndex=5;
        external.TabIndex=auto.TabIndex=6;sites.TabIndex=toggle.TabIndex=7;cancel.TabIndex=8;next.TabIndex=9;
        next.Enabled=false;
        input.TextChanged+=(_,_)=>{
            searchButton.Text=input.Text.TrimStart().StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)?"解析":"搜索";
            if(files.Visible){Preview(false);next.Enabled=false;next.Text="查看选集";seed=null;note.Text="请重新解析";}
        };
        bool CanSubmit()=>!duplicate&&!invalidFolder&&files.CheckedItems.Count>0&&
            (allowExisting.Checked||!files.CheckedIndices.Cast<int>().Any(i=>entries[i].Status=="已有"));
        allowExisting.TabIndex=4;
        allowExisting.CheckedChanged+=(_,_)=>next.Enabled=files.Visible&&CanSubmit();
        void Next(){
            ResetNotice();
            if(!files.Visible){if(list.SelectedItems.Count>0&&list.SelectedItems[0].Tag is Collection row)_=Search(row);return;}
            if(seed==null||!CanSubmit())return;
            if(CollectionAdded(hash)){note.Text=AddedMessage;next.Enabled=false;return;}
            var target=folderName.Text.Trim();
            if(!SafeDownloadName(target)){Invalid(targetField,"请输入有效的文件夹名称");return;}
            switch(CheckTarget(Path.Combine(Host.Root,target))){
                case TargetState.Occupied:Invalid(targetField,"目录已有内容，请换一个名称");return;
                case TargetState.Link:Invalid(targetField,"保存位置是链接，请换一个文件夹名称");return;
                case TargetState.Inaccessible:
                    Invalid(targetField,"无法访问或写入保存目录，请检查权限后重试，或换一个名称",retry:true);
                    return;
            }
            f.DialogResult=DialogResult.OK;
        }
        list.DoubleClick+=(_,_)=>{if(next.Enabled)Next();};
        list.SelectedIndexChanged+=(_,_)=>{if(!files.Visible)next.Enabled=list.SelectedItems.Count>0;};
        input.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(searchButton.Enabled)_=Search(null);}};
        files.ItemCheck+=(_,e)=>{
            if(duplicate){e.NewValue=e.CurrentValue;return;}
            if(!bulk&&e.CurrentValue!=e.NewValue)UpdateCount(files.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1),e.Index,e.NewValue==CheckState.Checked);
        };
        string Summary()=>$"{entries.Length} 个视频 · 可选缺集 {entries.Count(x=>x.Missing)} · 全选含已有、特典和手选项";
        void UpdateCount(int n,int changing=-1,bool check=false){
            int existing=files.CheckedIndices.Cast<int>().Count(i=>i!=changing&&entries[i].Status=="已有");
            if(check&&entries[changing].Status=="已有")existing++;
            allowExisting.Checked=false;
            allowExisting.Visible=existing>0;
            note.Width=f.LogicalToDeviceUnits(existing>0?315:entries.Any(x=>x.Missing)?540:688);
            if(!invalidFolder)note.Text=existing>0?$"已选 {n} 个视频 · 含 {existing} 个已有集":Summary();
            toggle.Text=n==files.Items.Count?"取消全选":"全选";
            next.Text=n==0?"选择剧集":$"添加下载  ·  {n} 集";next.Enabled=n>0&&!invalidFolder&&existing==0;
        }
        async Task Search(Collection? row,string? file=null){
            string query=input.Text.Trim();
            if(row==null&&file==null&&query.Length==0){input.Focus();return;}
            if(!searchButton.Enabled)return;
            next.Enabled=input.Enabled=external.Enabled=list.Enabled=local.Enabled=searchButton.Enabled=false;
            Preview(false);next.Text="查看选集";cancel.Text="取消";
            note.Text="正在读取…";
            try{
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                bool magnet=row==null&&file==null&&query.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase);
                timeout.CancelAfter(TimeSpan.FromSeconds(magnet?50:14));
                if(magnet){
                    if(!query.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||query.Any(char.IsControl)||!TryMagnetHash(query,out var key)){Invalid(queryField,"请检查磁链格式");return;}
                    note.Text="正在读取文件列表…";
                    list.Items.Clear();
                    if(CollectionAdded(key)){
                        note.Text=AddedMessage+" 选集范围未知。";
                        try{seed=await Downloader.CachedPreview(key,timeout.Token);}
                        catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return;}
                        if(seed==null)return;
                    }else seed=await client.PreviewMagnet(key,Host.Root,timeout.Token);
                }else if(row==null&&file==null){
                    if(query.Length>110){Invalid(queryField,"请检查番名或磁链");return;}
                    list.Items.Clear();
                    var rss=await feed(NyaaUrl(query),timeout.Token);
                    var rows=await Task.Run(()=>Collections(rss),timeout.Token);
                    token.ThrowIfCancellationRequested();
                    list.Items.AddRange(rows.Select(r=>new ListViewItem(new[]{r.Title,r.Seeds.ToString(),$"{r.Size/(1L<<30):0.0} GiB"}){Tag=r,ToolTipText=r.Title}).ToArray());
                    if(rows.Length>0)list.Items[0].Selected=true;
                    note.Text=rows.Length==0?"未找到合适的合集，试试外文名或打开本地种子。":$"{rows.Length} 个合集   ·   1080p   ·   按做种数排序";
                    return;
                }
                if(file!=null&&new FileInfo(file).Length>6<<20)throw new InvalidDataException();
                if(!magnet)seed=file==null?await torrent(row!.Url,timeout.Token):await File.ReadAllBytesAsync(file,timeout.Token);
                var batch=await Task.Run(()=>TorrentGuard.Local(seed!),timeout.Token);
                if(row!=null&&batch.Hash!=row.Hash)throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                hash=batch.Hash;
                paths=batch.Files.Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v").Order(StringComparer.OrdinalIgnoreCase).ToArray();
                if(paths.Length==0)throw new InvalidDataException();
                entries=CollectionFiles(paths,state.Jobs.Values);
                duplicate=CollectionAdded(hash);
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
                Preview(true);
                cancel.Text=list.Items.Count>0?"返回":duplicate?"关闭":"取消";
                if(duplicate){note.Text=AddedMessage;cancel.Focus();return;}
                var stem=paths[0].Contains('/')?paths[0].Split('/')[0]:Path.GetFileNameWithoutExtension(paths[0]);
                var suggested=Feed.FolderName(stem);
                if(suggested.Length>70)suggested=suggested[..70];
                if(!SafeDownloadName(suggested))suggested="下载_"+hash[..8];
                if(CheckTarget(Path.Combine(Host.Root,suggested)) is TargetState.Occupied or TargetState.Link)suggested+="_"+hash[..8];
                folderName.Text=suggested;
                if(entries is [{Missing:true}])files.Items[0].Checked=true;

                toggle.Text="全选";next.Text=files.CheckedItems.Count==1?"开始下载":"选择剧集";
                note.Text=Summary();
            }catch(InvalidOperationException ex){if(!token.IsCancellationRequested)note.Text=ex.Message;}
            catch(Exception ex)when(ex is HttpRequestException or IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or XmlException or OperationCanceledException){
                if(!token.IsCancellationRequested)note.Text="读取失败，请检查网络、种子格式和大小限制。";
            }finally{
                if(!token.IsCancellationRequested){input.Enabled=external.Enabled=list.Enabled=local.Enabled=searchButton.Enabled=true;next.Enabled=files.Visible?CanSubmit():list.SelectedItems.Count>0;
                    if(note.ForeColor!=muted)input.Focus();
                }
            }
        }
        f.FormClosing+=(_,_)=>stop.Cancel();
        ScaleDialog(f);
        if(initialFile!=null)f.Shown+=(_,_)=>_=Search(null,initialFile);
        if(f.ShowDialog(this)!=DialogResult.OK||!CanSubmit()||seed==null||BlockedByPause())return;
        var selected=files.CheckedIndices.Cast<int>().Select(i=>paths[i]).ToArray();
        bool chinese=auto.Checked;
        add(seed,hash,selected,chinese,folderName.Text.Trim());
    }
    void AddCollection(byte[] seed,string hash,string[] selected,bool chinese,string name){
        _=Work(async()=>{
            if(CollectionAdded(hash)){
                status.Text=AddedMessage;return;
            }
            string folder=Path.Combine(Host.Root,name);
            if(Directory.Exists(folder)&&(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)||Directory.EnumerateFileSystemEntries(folder).Any())){status.Text="合集目录已存在，请先检查文件。";return;}

            string id=(2000000000L+Convert.ToUInt32(hash[..7],16)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            while(state.Jobs.Keys.Any(k=>k.StartsWith(id+"-",StringComparison.Ordinal)))id=(long.Parse(id)+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string key=id+"-1";
            await client.AddSelection(seed,folder,hash,selected);
            state.Jobs.Add(key,new Job(key,name,1,$"{name} · {selected.Length} 集",hash,folder,Origin:JobOrigin.ManualMagnet,MatchChinese:chinese){
                SelectedEpisode=SelectionNumber(selected),ManualVideos=selected
            });
            if(Paused)prefs.Resume.Add(hash);
            state.Save();prefs.Save();
            if(!Paused)await client.Start(hash);
            tasks=(await client.List()).ToDictionary(x=>x.hash);
            status.Text=$"已添加 {selected.Length} 集"+(Paused?" · 已暂停":"");
        });
    }
}
