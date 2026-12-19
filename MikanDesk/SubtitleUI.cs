using System.Net.Http;
using System.Text.Json;
partial class Desk {
    readonly SubtitleCatalog subtitles=new();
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
        SubtitleEntry? entry=null;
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
                if(SubtitleCatalog.Provider(stem)==null){
                    note.Text="暂支持 SweetSub 和北宇治字幕组的原始文件名。";return;
                }
                if(!write){
                    entry=await subtitles.Find(stem,token);
                    if(token.IsCancellationRequested)return;
                    note.Text=entry==null?"没有同版本字幕，未匹配其他版本。":
                        $"{entry.Source}  ·  {(entry.Suffix==".chs.ass"?"简中":"繁中")}  ·  ASS\n保存到视频旁，不改动视频。";
                    save.Enabled=entry!=null;
                }else if(entry!=null){
                    note.Text="正在保存…";
                    await SubtitleCatalog.Download(video,entry,token);
                    if(token.IsCancellationRequested)return;
                    note.Text="外挂字幕已保存  ·  "+entry.Source;
                    close.Focus();
                }
            }catch(Exception ex)when(ex is IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException
                or InvalidDataException or JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException){
                if(!token.IsCancellationRequested)note.Text=write?"未能保存，请检查网络、文件与目录权限。":"字幕索引暂不可用，请稍后重试。";
            }finally{busy=false;}
        }
        f.FormClosing+=(_,_)=>cancel.Cancel();
        f.Shown+=(_,_)=>_=Run(false);
        ScaleDialog(f);
        f.ShowDialog(this);
    }
}
