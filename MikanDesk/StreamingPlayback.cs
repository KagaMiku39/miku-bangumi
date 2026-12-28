using System.Diagnostics;

partial class Desk {
    // REQ-042: the streaming coordinator lives on the same injected Downloader
    // as the rest of the desk, so isolated tests can run it against a fake qB.
    Process? LaunchStream(string url,string[] subtitles){
        if(testing){PreviewPlayback?.Invoke(url);return null;}
        return Host.PlayStream(url,prefs.Player,subtitles);
    }
    void NoteStream(string message){
        if(IsDisposed||Disposing)return;
        status.Text=message;
        if(message.Contains("未恢复")||message.Contains("未能")||message.Contains("失败")||message.Contains("无法"))
            Sync.Note("边下边看 · "+message);
    }
}
