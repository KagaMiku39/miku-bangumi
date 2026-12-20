using System.Net.Http;
using System.Text.Json;
partial class Desk {
    readonly SubtitleCatalog subtitles=new();
    bool matching;
    readonly Dictionary<string,long> subtitleRetry=new(StringComparer.OrdinalIgnoreCase);
    async Task MatchFinished(){
        if(matching||testing||IsDisposed)return;
        var job=state.Jobs.Values.FirstOrDefault(j=>j.MatchChinese&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&
            t.progress>=1&&subtitleRetry.GetValueOrDefault(j.Hash)<=Environment.TickCount64);
        if(job==null)return;
        matching=true;
        subtitleRetry[job.Hash]=Environment.TickCount64+3600000;
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var token=timeout.Token;
            int saved=0,skipped=0;
            foreach(string name in await client.CompletedVideos(job.Hash)){
                if(IsDisposed||state.Jobs.GetValueOrDefault(job.Key)!=job)return;
                var video=Path.GetFullPath(Path.Combine(job.Folder,name));
                bool Safe(){
                    if(!video.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)||
                        !video.StartsWith(Path.TrimEndingDirectorySeparator(job.Folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                        !File.Exists(video)||File.GetAttributes(video).HasFlag(FileAttributes.ReparsePoint))return false;
                    for(var d=Directory.GetParent(video);d!=null;d=d.Parent){
                        if(d.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
                        if(Same(d.FullName,Host.Root))return true;
                    }
                    return false;
                }
                if(!Safe()||SubtitleCatalog.HasSidecar(video))continue;
                var entry=await subtitles.Find(Path.GetFileNameWithoutExtension(video),token);
                if(entry==null){skipped++;continue;}
                var data=await SubtitleCatalog.Prepare(video,entry,token);
                if(!data.Verified){skipped++;continue;}
                if(IsDisposed||state.Jobs.GetValueOrDefault(job.Key)!=job||!Safe())return;
                await SubtitleCatalog.Save(video,data.Entry,data.Data,token);
                saved++;
            }
            if(skipped==0)subtitleRetry[job.Hash]=long.MaxValue;
            if(saved+skipped>0)Sync.Note($"字幕 · 已保存 {saved} 集 · 未确认 {skipped} 集");
        }catch(Exception ex){Sync.Note("字幕匹配中断 · "+ex.GetType().Name);}
        finally{matching=false;}
    }
    void MatchSubtitles(){
        using var picker=new OpenFileDialog{Title="选择视频匹配中文字幕",InitialDirectory=Host.Root,CheckFileExists=true,
            Filter="视频文件|*.mkv;*.mp4;*.m4v;*.webm;*.ts",RestoreDirectory=true};
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        SubtitleDialog(picker.FileName);
    }
    internal void SubtitleDialog(string video){
        video=Path.GetFullPath(video);
        using var cancel=new CancellationTokenSource();
        using var f=Dialog("匹配中文字幕",540,189);
        var stem=Path.GetFileNameWithoutExtension(video);
        Say(f,Path.GetFileName(video),24,14,492,34,true);
        var note=Say(f,"正在核对字幕版本…",24,52,492,52);
        SubtitleCatalog.Prepared? prepared=null;
        var close=Command(f,"关闭",266,128,108,f.Close);
        bool busy=false;
        SoftButton? save=null;
        save=Command(f,"保存外挂",384,128,132,()=>_=Run(true),true);
        save.Enabled=false;
        async Task Run(bool write){
            if(save==null||busy||cancel.IsCancellationRequested)return;
            busy=true;save.Enabled=false;
            var token=cancel.Token;
            try{
                if(!File.Exists(video)){note.Text="视频已移动或删除";return;}
                if(SubtitleCatalog.HasSidecar(video)){note.Text="已有外挂字幕，已保留原文件。";return;}
                if(!write){
                    var match=await subtitles.Find(stem,token);
                    if(token.IsCancellationRequested)return;
                    if(match==null){note.Text="未找到匹配的中文字幕。";return;}
                    note.Text="正在核对字幕时间轴…";
                    prepared=await SubtitleCatalog.Prepare(video,match,token);
                    if(token.IsCancellationRequested)return;
                    var hint=!match.Cross?"同版本":!prepared.Verified?"跨版本 · 时间轴未确认，将保存原轴":
                        $"已校准 · {prepared.Fit!.ShiftMs/1000d:+0.00;-0.00;0} 秒";
                    note.Text=$"{match.Source}  ·  {match.Language}  ·  ASS\n{hint}";
                    save.Enabled=true;
                }else if(prepared!=null){
                    var entry=prepared.Entry;
                    note.Text="正在保存…";
                    await SubtitleCatalog.Save(video,entry,prepared.Data,token);
                    if(token.IsCancellationRequested)return;
                    note.Text="外挂字幕已保存  ·  "+entry.Source;
                    close.Focus();
                }
            }catch(Exception ex)when(ex is IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException
                or InvalidDataException or JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or TimeoutException){
                if(!token.IsCancellationRequested)note.Text=write?"未能保存，请检查网络、文件与目录权限。":"字幕索引暂不可用，请稍后重试。";
            }finally{busy=false;}
        }
        f.FormClosing+=(_,_)=>cancel.Cancel();
        f.Shown+=(_,_)=>_=Run(false);
        ScaleDialog(f);
        f.ShowDialog(this);
    }
}
