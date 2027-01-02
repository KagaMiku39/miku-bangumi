using System.Runtime.InteropServices;

partial class Desk {
    static Uri? WatchService(){
        string path=Path.Combine(AppContext.BaseDirectory,"watch-service.txt");
        try{
            if(!File.Exists(path)||new FileInfo(path).Length>512)return null;
            if(Uri.TryCreate(File.ReadAllText(path).Trim(),UriKind.Absolute,out var url)&&
                url.UserInfo==""&&url.PathAndQuery=="/v1/watch"&&url.Fragment==""&&
                (url.Scheme=="wss"||url.Scheme=="ws"&&url.Host=="127.0.0.1"))return url;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }

    [DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=CharSet.Unicode)]
    static extern IntPtr WatchCue(IntPtr window,uint message,IntPtr showOnFocus,string text);
    bool EditWatchName(Form owner){
        using var f=Dialog("同看昵称",380,142);

        var field=Put(f,new CollectionField("同看昵称","例如：星空",32),20,12,340,44);
        field.Edit.Text=WatchNames.Valid(prefs.WatchName)?prefs.WatchName:"";
        var tip=Say(f,"",23,56,336,29);
        Command(f,"取消",150,87,98,f.Close);
        var save=Command(f,"保存",260,87,100,()=>{
            string name=field.Edit.Text.Trim();
            if(!WatchNames.Valid(name)){
                field.Error();tip.Text="昵称限 1–10 个字，请检查符号";return;
            }
            string previous=prefs.WatchName;
            prefs.WatchName=name;
            try{prefs.Save();}
            catch{prefs.WatchName=previous;tip.Text="未能保存，请检查本机写入权限。";return;}
            f.DialogResult=DialogResult.OK;
        },true);
        ScaleDialog(f);
        f.AcceptButton=save;
        void ValidateName(){
            string name=field.Edit.Text.Trim();
            save.Enabled=WatchNames.Valid(name);
            tip.Text=name.Length==0?"":
                save.Enabled?"":name.EnumerateRunes().Count()>10?"最多 10 个字":"请换个昵称，含不支持的符号";
        }
        field.Edit.TextChanged+=(_,_)=>ValidateName();
        ValidateName();
        f.Shown+=(_,_)=>{WatchCue(field.Edit.Handle,0x1501,1,field.Edit.PlaceholderText);field.Edit.Focus();field.Edit.SelectAll();};
        return f.ShowDialog(owner)==DialogResult.OK;
    }

    void WatchPanel(Form owner,Uri service,string id,Func<Episode> selected,Func<List<Episode>> episodes,
        Func<bool> blocked,CancellationToken token){
        string series=WatchWire.Series(id);
        Say(owner,"一起看",747,14,85,32,true);
        var rename=Command(owner,"改昵称",856,12,92,()=>{});
        rename.Quiet=true;
        rename.Click+=(_,_)=>EditWatchName(owner);
        var note=Say(owner,"查找中…",747,326,206,46);
        var list=Put(owner,new ShelfPanel{WrapContents=false,FlowDirection=FlowDirection.TopDown},743,56,214,264);

        Say(owner,"直连时双方可见公网 IP",747,372,206,30);
        var share=Put(owner,new SwitchBox{Text="共享我的播放"},747,410,204,36);
        string Selection()=>selected().Number>0?$"共享第 {selected().Number} 集":"共享我的播放";
        share.Text=Selection();
        bool busy=false,loading=false;
        WatchListing[] last=[];
        async Task Open(WatchListing? row){
            if(busy||blocked()){note.Text="正在处理选集，请稍后重试";return;}
            var ep=row==null?selected():episodes().FirstOrDefault(e=>e.Id==id&&e.Number==row.Episode&&e.Job is {Local:false,ExtraLabel:null});
            if(ep?.Job is not {Local:false,ExtraLabel:null} job||ep.Id!=id||ep.Number<=0||
                !EpisodeOption(ep,true).Allowed||!tasks.TryGetValue(ep.Hash,out var transfer)||!Own(job,transfer)){
                note.Text="请先在内置下载器准备同一集正片";return;
            }
            busy=true;list.Enabled=share.Enabled=rename.Enabled=false;
            note.Text="正在核对资源…";
            object lease=new();
            try{
                if(!WatchNames.Valid(prefs.WatchName)&&!EditWatchName(owner)){note.Text="已取消同看";return;}
                string vlc=Host.FindVlc()??throw new NotSupportedException("请先安装 VLC 3 x64");
                var target=StreamProbe.BuildTarget(ep.Hash,await client.Properties(ep.Hash),await client.FilesDetail(ep.Hash),out _);
                token.ThrowIfCancellationRequested();
                if(target==null||job.MainVideo!=null&&!job.MainVideo.Replace('\\','/').Equals(target.Name,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("无法确认同一正片，请检查下载任务");
                string source;
                if(transfer.progress>=1||ReadyVideo(job,transfer)){
                    source=Path.GetFullPath(Path.Combine(job.Folder,target.Name));
                    if(!StreamFiles.FolderSafe(Host.Root,Path.GetDirectoryName(source)!)||
                        !StreamFiles.TryRead(Host.Root,job.Folder,target.Name,0,1,out _)||
                        new FileInfo(source).Length!=target.FileSize)throw new IOException();
                }else{
                    var started=await Streams.Begin(ep.Hash,job.Folder,Paused,lease);
                    if(!started.Started)throw new InvalidOperationException(started.Message);
                    note.Text="正在缓冲已校验分片…";
                    while(true){
                        token.ThrowIfCancellationRequested();
                        var stream=Streams.WatchSession(ep.Hash,lease);
                        if(stream==null||stream.Target!=target)throw new IOException();
                        if(stream.Playable){source=stream.Url!;break;}
                        await Task.Delay(500,token);
                    }
                }
                ushort port=0;
                try{port=await client.WatchPort(ep.Hash);}catch(Exception){/* Timeline works without peer discovery. */}
                token.ThrowIfCancellationRequested();
                if(state.Jobs.GetValueOrDefault(ep.Key)?.Hash!=ep.Hash)throw new IOException();
                var hello=new WatchHello(row==null?"host":"guest",series,WatchResource.Id(target),ep.Number,row?.Room??default,port,row==null?prefs.WatchName:"");
                note.Text=WatchWindow(owner,service,hello,vlc,source,ep.Hash,row?.Name??"");
            }catch(OperationCanceledException)when(token.IsCancellationRequested){}
            catch(Exception e){if(!token.IsCancellationRequested)note.Text=e is InvalidOperationException or NotSupportedException?e.Message:"无法播放，请检查下载任务与播放器";}
            finally{
                await Streams.Leave(ep.Hash,watchOwner:lease);
                if(!token.IsCancellationRequested){busy=false;list.Enabled=share.Enabled=rename.Enabled=true;}
            }
        }
        share.CheckedChanged+=async (_,_)=>{
            if(!share.Checked)return;
            await Open(null);
            if(!token.IsCancellationRequested)share.Checked=false;
        };
        async Task RefreshRooms(){
            if(busy||loading||token.IsCancellationRequested)return;
            loading=true;
            try{
                var rows=await WatchWire.List(service,series,token);
                if(token.IsCancellationRequested||busy)return;
                if(rows.SequenceEqual(last)&&list.Controls.Count>0)return;
                last=rows;
                int offset=-list.AutoScrollPosition.Y;
                list.SuspendLayout();
                try{
                while(list.Controls.Count>0)list.Controls[0].Dispose();
                note.Text=rows.Length==0?"暂无分享":"";
                foreach(var row in rows){
                    string tag=WatchNames.Display(row,rows);
                    var button=Command(list,tag,0,0,180,()=>_=Open(row));
                    button.EpisodeStatus=$"{(row.Guests==9?"已满":"加入")}  ·  第 {row.Episode} 集  ·  {row.Guests+1}/10 人";
                    button.Size=owner.LogicalToDeviceUnits(new Size(180,54));
                    button.Enabled=row.Guests<9;
                    if(button.Enabled){button.BackColor=mint;button.ForeColor=accent;}
                    button.AccessibleName=button.Text+" "+button.EpisodeStatus;
                }
                }finally{list.ResumeLayout(true);list.AutoScrollPosition=new Point(0,offset);}
            }catch(Exception){if(!token.IsCancellationRequested&&!busy){last=[];while(list.Controls.Count>0)list.Controls[0].Dispose();note.Text="暂时无法连接";}}
            finally{loading=false;}
        }
        var timer=new System.Windows.Forms.Timer{Interval=500};
        int ticks=0;
        timer.Tick+=(_,_)=>{
            if(!busy)share.Text=Selection();
            if(++ticks%12==0)_=RefreshRooms();
        };
        owner.Shown+=(_,_)=>{timer.Start();_=RefreshRooms();};
        owner.FormClosed+=(_,_)=>timer.Dispose();
    }
}
