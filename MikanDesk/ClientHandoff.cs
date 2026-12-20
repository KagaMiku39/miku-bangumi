using System.Diagnostics;
using System.Text;

// A user-initiated copy. Never move files or edit the internal queue.
internal sealed record ClientItem {
    public string Name {get;}
    public string Hash {get;}
    public string Original {get;}
    public string Magnet=>"magnet:?xt=urn:btih:"+Hash;
    public string Folder(ExternalKind kind)=>Path.Combine(Host.Root,External.Name(kind),Hash[..8]+"-"+Hash[^8..]);
    internal ClientItem(string title,string hash,string original=""){
        if(hash is not {Length:40}||!hash.All(Uri.IsHexDigit))throw new InvalidDataException();
        Hash=hash.ToLowerInvariant();
        string clean=new string(title.Where(c=>!char.IsControl(c)&&c is not ('\u2028' or '\u2029')).ToArray()).Trim();
        Name=clean.Length==0?Hash[..8]:clean;
        if(original.Length>0&&(!Path.IsPathFullyQualified(original)||original.Any(char.IsControl)))throw new InvalidDataException();
        Original=original;
    }
    internal static string ListText(IEnumerable<ClientItem> items,ExternalKind kind){
        var b=new StringBuilder($"米库追番 · {External.Name(kind)}下载清单\r\n每条磁链对应一个独立目录。请勿与内置下载共用文件。\r\n");
        foreach(var item in items){
            b.AppendLine().AppendLine(item.Name).AppendLine(item.Magnet).AppendLine("建议目录").AppendLine(item.Folder(kind));
            if(item.Original.Length!=0)b.AppendLine("米库原目录（仅供核对）").AppendLine(item.Original);
        }
        return b.ToString();
    }
    internal static void CheckParents(string path){
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
            if(d.LinkTarget!=null||d.Exists&&d.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
    }
    internal string PrepareFolder(ExternalKind kind){
        var path=Path.GetFullPath(Folder(kind));
        if(!path.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)||
           Original.Length>0&&Path.TrimEndingDirectorySeparator(Path.GetFullPath(Original)).Equals(path,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        CheckParents(path);
        if(Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any())throw new IOException();
        Directory.CreateDirectory(path);
        return path;
    }
    // Only use metadata from this installation. Check v1 info hash and all file names.
    internal string? Seed(){
        foreach(var path in new[]{Downloader.Cache(Hash),Path.GetFullPath(Path.Combine("qb","profile","qBittorrent","data","BT_backup",Hash+".torrent"))}){
            try{
                var file=new FileInfo(path);
                if(!file.Exists||file.Length is <1 or >6*1024*1024||file.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                CheckParents(file.DirectoryName!);
                Downloader.Validate(File.ReadAllBytes(file.FullName),Hash);
                return path;
            }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OverflowException){}
        }
        return null;
    }
    internal string[] Arguments(ExternalKind kind){
        string? seed=Seed();
        return kind switch{
            ExternalKind.BitComet when seed!=null=>[seed,"--output",Folder(kind)],
            ExternalKind.BitComet=>["--url",Magnet],
            ExternalKind.Thunder when seed!=null=>[seed,"-StartType:torrent"],
            ExternalKind.Thunder=>[Magnet,"-StartType:magnet"],
            _=>throw new ArgumentOutOfRangeException(nameof(kind))};
    }
    internal void Launch(ExternalKind kind){
        string exe=External.Find(kind)??throw new FileNotFoundException();
        var args=Arguments(kind);
        PrepareFolder(kind);
        var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new InvalidOperationException();
    }
}
partial class Desk {
    internal static ClientItem? ForClient(Job job,Transfer? transfer){
        if(job.Local||transfer?.progress>=1)return null;
        if(job.Origin==JobOrigin.ManualMagnet&&Path.GetFileName(job.Folder).StartsWith("合集_",StringComparison.Ordinal))return null;
        string caption=job.Origin==JobOrigin.ManualMagnet?job.Name:$"{job.Name} · 第 {job.Episode} 集";
        return new ClientItem(caption,job.Hash,job.Folder);
    }
    void SendSelectedToClient(Job[] selected){
        try{
            var items=selected.Select(j=>ForClient(j,tasks.GetValueOrDefault(j.Hash))).OfType<ClientItem>()
                .DistinctBy(i=>i.Hash).ToArray();
            if(items.Length==0){status.Text="请选择未完成的单集或磁链任务";return;}
            ClientDialog(this,items,selected.Length-items.Length);
        }catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or NotSupportedException){
            status.Text="任务路径或磁链无效，未发送";
        }
    }
    void ClientDialog(Form owner,ClientItem[] items,int skipped=0){
        using var f=Dialog("外部下载",624,353);
        int current=0;
        var kind=prefs.Engine=="Thunder"?ExternalKind.Thunder:ExternalKind.BitComet;
        var picker=Put(f,new ChoiceBar("下载器",kind==ExternalKind.BitComet?0:1,"比特彗星","迅雷"),24,14,275,35);
        var source=Say(f,"",310,14,290,35);
        source.TextAlign=ContentAlignment.MiddleRight;
        var title=Say(f,"",24,62,410,34,true);
        var count=Say(f,"",486,62,74,34);
        count.TextAlign=ContentAlignment.MiddleCenter;
        var prev=Put(f,new SoftButton{Text="‹",BackColor=soft,ForeColor=ink,AccessibleName="上一项"},442,62,42,36);
        var nextItem=Put(f,new SoftButton{Text="›",BackColor=soft,ForeColor=ink,AccessibleName="下一项"},558,62,42,36);
        TextBox Field(string name,int top){
            var frame=Put(f,new Panel{BackColor=soft},24,top,447,38);
            return Put(frame,new TextBox{ReadOnly=true,AccessibleName=name,BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink},8,8,430,24);
        }
        var link=Field("磁链",114);
        var folder=Field("建议目录",166);
        Say(f,"打开时复制建议目录，请核对后再下载。米库原任务保持不变。",24,211,576,26);
        var info=Say(f,"",24,241,576,32);
        var sent=new HashSet<(ExternalKind,string)>();
        SoftButton send=null!;
        send=Command(f,"打开比特彗星",448,292,152,()=>{
            var item=items[current];
            if(sent.Contains((kind,item.Hash)))return;
            try{
                item.Launch(kind);
                sent.Add((kind,item.Hash));
                if(!Copy(item.Folder(kind),"已复制目录，请在外部下载器中核对。"))info.Text="请手动复制目录并核对任务。";
                UpdateLaunch();
            }catch(FileNotFoundException){info.Text="未找到下载器，可到设置 → 扩展选择程序，或复制磁链。";}
            catch(IOException){info.Text="目录已有文件或不可用，请核对后手动新建任务。";}
            catch(Exception){info.Text="无法打开下载器，可复制磁链后手动添加。";}
        },true);
        void UpdateLaunch(){send.Enabled=!sent.Contains((kind,items[current].Hash));send.Text=send.Enabled?"打开"+External.Name(kind):"已发送";}
        bool Copy(string text,string done){
            try{Clipboard.SetText(text);info.Text=done;return true;}
            catch{info.Text="剪贴板忙，请重试";return false;}
        }
        void ShowItem(int index){
            current=index;var item=items[index];
            count.Text=$"{index+1}/{items.Length}";title.Text=item.Name;
            link.Text=item.Magnet;folder.Text=item.Folder(kind);
            source.Text=item.Seed()!=null?"已校验种子 · 优先使用":"仅磁链 · 需等待解析";
            info.Text=skipped>0?$"已跳过 {skipped} 项（本地、已完成、合集选集或重复任务）":
                kind==ExternalKind.BitComet?"可在比特彗星中登录通行证，增加长效种子连接。":"";
            prev.Enabled=index>0;nextItem.Enabled=index+1<items.Length;UpdateLaunch();
        }
        prev.Click+=(_,_)=>ShowItem(current-1);
        nextItem.Click+=(_,_)=>ShowItem(current+1);
        picker.SelectedIndexChanged+=(_,_)=>{kind=picker.SelectedIndex==0?ExternalKind.BitComet:ExternalKind.Thunder;ShowItem(current);};
        Command(f,"复制磁链",484,115,116,()=>Copy(link.Text,"已复制当前磁链"));
        Command(f,"复制目录",484,167,116,()=>Copy(folder.Text,"已复制建议保存目录"));
        Command(f,"导出 TXT",24,292,120,()=>{
            using var save=new SaveFileDialog{Filter="文本文件 (*.txt)|*.txt",FileName=$"米库下载清单-{DateTime.Now:yyyyMMdd-HHmmss}.txt",DefaultExt="txt",AddExtension=true,OverwritePrompt=true,RestoreDirectory=true};
            if(save.ShowDialog(f)!=DialogResult.OK)return;
            try{
                if(!Path.GetExtension(save.FileName).Equals(".txt",StringComparison.OrdinalIgnoreCase)){info.Text="请选择 .txt 文件";return;}
                File.WriteAllText(save.FileName,ClientItem.ListText(items,kind),new UTF8Encoding(true));
                info.Text=$"已导出 {items.Length} 条磁链和目录";
            }catch(Exception){info.Text="无法保存清单，请选择其他位置";}
        });
        if(items.Length>1)Command(f,"复制全部磁链",156,292,145,()=>Copy(string.Join("\r\n",items.Select(i=>i.Magnet)),"已复制全部磁链，可在下载器中批量新建。"));
        Command(f,"关闭",338,292,98,f.Close);
        ShowItem(0);ScaleDialog(f);if(testing)f.Opacity=0;f.ShowDialog(owner);
    }
}
