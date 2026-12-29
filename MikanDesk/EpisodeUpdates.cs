partial class Desk {
    bool manualSync,rssFailed,directFailed;
    int pendingUpdates;
    long remindAfter;

    bool IsFollowUpdate(Job job)=>job.Origin==JobOrigin.AutoFollow&&!job.Local&&job.Episode>0&&
        DirectStore.All.TryGetValue(IdOf(job.Key),out var sub)&&sub.Baseline>=0&&job.Episode>sub.Baseline;
    int CountUpdates(HashSet<string> before)=>state.Jobs.Values.Count(j=>!before.Contains(j.Key)&&IsFollowUpdate(j));

    // Merge nearby source completions. The OS controls display duration and quiet hours.
    void NotifyUpdates(int count){
        if(count<=0||quit||IsDisposed)return;
        pendingUpdates+=count;
        remindAfter=Environment.TickCount64+3000;
    }
    void ShowUpdates(){
        if(pendingUpdates==0||busy||directWorking||Environment.TickCount64<remindAfter)return;
        int count=pendingUpdates;
        pendingUpdates=0;
        if(!tray.Visible||quit||IsDisposed)return;
        tray.ShowBalloonTip(5000,"米库追番 · 发现新集",$"已添加 {count} 集，点击前往下载页调整计划。",ToolTipIcon.Info);
    }
    void OpenUpdates(){
        if(quit||IsDisposed)return;
        Display();
        if(!Enabled||managing)return;
        SelectPage(Page.Downloads);
        jobActions.FirstOrDefault(b=>b.Text=="下载计划")?.Focus();
    }

    internal static string FloatStatus(IEnumerable<Transfer> owned,bool syncing,bool failed,bool paused,bool planned){
        if(owned.Any(t=>t.state is "error" or "missingFiles"))return "下载失败";
        if(syncing)return "正在同步";
        if(failed)return "同步异常";
        if(owned.Any(t=>t.progress<1&&t.state is "downloading" or "forcedDL" or "stalledDL"))return "下载中";
        if(paused)return "已暂停";
        if(planned||owned.Any(t=>t.progress<1&&t.state is "queuedDL" or "metaDL" or "forcedMetaDL" or "checkingDL"))return "排队中";
        return owned.Any(t=>t.progress<1&&Stopped(t))?"已暂停":"";
    }
}
