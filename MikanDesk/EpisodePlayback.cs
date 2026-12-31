partial class Desk {
    // FillExtras records the verified main before enabling additional files.
    // Only that file may play while the torrent is incomplete or unhealthy.
    bool ReadyVideo(Job clip,Transfer? t){
        if(clip.MainVideo==null)return false;
        var saved=state.Jobs.GetValueOrDefault(clip.Key);
        bool verified=saved?.Hash==clip.Hash&&saved.MainVideo==clip.MainVideo&&Same(saved.Folder,clip.Folder);
        return (verified||t is {progress:>=1,state:not ("error" or "missingFiles")})&&MainReady(clip);
    }
    PlayOption EpisodeOption(Episode ep,bool playerReady){
        if(!state.Jobs.TryGetValue(ep.Key,out var job))
            return new("待下载","请先在「选集下载」中选择这集。");
        if(job.Hash!=ep.Hash||ep.Job==null||ep.Job.Hash!=ep.Hash||ep.Job.Key!=ep.Key||!Same(job.Folder,ep.Job.Folder))
            return new("已更新","任务已更新，请重新打开选集。");
        var t=tasks.GetValueOrDefault(ep.Hash);
        var video=ep.Job.MainVideo==null?job:ep.Job;
        if(video.MainVideo!=null)return ReadyVideo(video,t)
            ?new("可播放","点击播放已下载的视频。",true,true)
            :new("待检查","请在下载列表检查视频文件和下载进度。");
        if(!job.Local&&t?.state is ("error" or "missingFiles"))return new("任务异常","请在下载列表检查文件和任务状态。");
        if(job.Local||t?.progress>=1)
            return new("可播放","点击播放已下载的视频。",true,true);
        return StreamOption(job,t,playerReady);
    }

    void BindPlaybackList(Form f,ListView list,System.Windows.Forms.Timer refresh){
        list.MultiSelect=false;
        list.Columns[2].Text="状态 / 下载进度";
        bool playerReady=StreamPlayerReady();
        var hint=Say(f,"选择一集查看播放条件。",24,409,732,32);
        Episode? SelectedEpisode()=>list.SelectedItems.Count==1?list.SelectedItems[0].Tag as Episode:null;
        void UpdateRows(){
            foreach(ListViewItem row in list.Items){
                var ep=(Episode)row.Tag!;
                var option=EpisodeOption(ep,playerReady);
                string value=option.Label;
                if(!option.Complete&&tasks.TryGetValue(ep.Hash,out var task))value+=$" {task.progress:P0}";
                if(row.SubItems[2].Text!=value)row.SubItems[2].Text=value;
            }
            if(SelectedEpisode() is {} selected)hint.Text=EpisodeOption(selected,playerReady).Hint;
        }
        void Pick(){
            if(SelectedEpisode() is not {} x)return;
            var option=EpisodeOption(x,playerReady);
            if(!option.Allowed){hint.Text=option.Hint;return;}
            f.Tag=x;f.DialogResult=DialogResult.OK;
        }
        list.SelectedIndexChanged+=(_,_)=>hint.Text=SelectedEpisode() is {} ep?EpisodeOption(ep,playerReady).Hint:"请选择一集。";
        list.KeyDown+=(_,e)=>{if(e.KeyCode is Keys.Enter or Keys.Space){e.SuppressKeyPress=true;Pick();}};
        refresh.Tick+=(_,_)=>UpdateRows();
        UpdateRows();refresh.Start();
        list.DoubleClick+=(_,_)=>Pick();Command(f,"播放所选",598,450,157,Pick,true);
    }
}
