partial class Desk {
    TrayStrip DownloadMenu(){
        var menu=new TrayStrip{AccessibleName="下载任务"};
        Job[] scope=[];
        var header=menu.Items.Add("已选任务");
        header.Enabled=false;
        ToolStripItem Add(string text,string action,string hint=""){
            var item=menu.Items.Add(text,null,(_,_)=>{
                if(scope.Length==0||scope.Length!=jobs.SelectedItems.Count||!scope.ToHashSet().SetEquals(MarkedJobs())){
                    status.Text="所选任务已变化，请重新打开菜单。";return;
                }
                if(action is "keep" or "recycle")
                    _=ClearCompletedDownloads(action=="keep"?RemovalMode.Keep:RemovalMode.Recycle,true);
                else _=Act(action);
            });
            item.ToolTipText=hint;
            item.AccessibleDescription=hint;
            return item;
        }
        var play=Add("播放   Enter","play");
        var leave=Add("停止边看（恢复普通下载）","leave","仅结束所选任务的供流并恢复下载策略，不关闭播放器。");
        leave.Available=false;
        menu.Items.Add(new ToolStripSeparator());
        var stop=Add("暂停所选","stop");
        var resume=Add("继续所选","resume");
        var external=Add("外部下载…","external");
        var change=Add("换下载器…","change");
        menu.Items.Add(new ToolStripSeparator());
        var copy=Add("复制原目录","copy");
        var folder=Add("打开目录","folder");
        menu.Items.Add(new ToolStripSeparator());
        Add("移除任务…","keep","仅移除任务，保留文件。");
        Add("移除并删除文件…","recycle","核对归属后移到回收站。");
        menu.Opening+=(_,e)=>{
            scope=MarkedJobs();
            if(scope.Length==0||scope.Length!=jobs.SelectedItems.Count){e.Cancel=true;return;}
            header.Text=menu.AccessibleName=$"已选 {scope.Length} 项下载";
            leave.Available=scope.Any(j=>streams?.Has(j.Hash)==true);
            copy.Enabled=folder.Enabled=scope.Length==1;
            play.Text="选集播放…   Enter";
            play.Enabled=true;
            play.ToolTipText="";
            if(scope is [var job]){
                var t=tasks.GetValueOrDefault(job.Hash);
                bool complete=job.Local||t?.progress>=1||job.MainVideo!=null&&ReadyVideo(job,t);
                var option=complete?new PlayOption("播放","播放本地视频",true):StreamOption(job,t,StreamPlayerReady());
                play.Text=complete?"播放   Enter":"边下边看   Enter";
                play.Enabled=option.Allowed;
                play.ToolTipText=option.Hint;
            }
            play.AccessibleDescription=play.ToolTipText;
            foreach(var item in new[]{stop,resume,external,change}){
                item.Enabled=!PausedQueue&&!changingPause;
                item.ToolTipText=prefs.StrictPause?StrictHint:Paused?PausedHint:"";
            }
            stop.Enabled&=scope.Any(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&Active(t));
            resume.Enabled&=scope.Any(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&Stopped(t));
        };
        return menu;
    }
}
