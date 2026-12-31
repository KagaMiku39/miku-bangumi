partial class Desk {
    bool manualSync,rssFailed,directFailed;

    bool IsFollowUpdate(Job job)=>job.Origin==JobOrigin.AutoFollow&&!job.Local&&job.Episode>0&&
        DirectStore.All.TryGetValue(IdOf(job.Key),out var sub)&&sub.Baseline>=0&&job.Episode>sub.Baseline;

    static string SelectionNumber(string[] paths){
        if(paths.Length!=1)return "合集";
        var row=CollectionFiles(paths,[])[0];
        if(row.Status is "手选" or "特典"&&row.Episode!="—")return row.Episode;
        return row.Missing&&FileEpisode(paths[0]) is {} episode?episode.Episode.ToString("00"):
            row.Status=="特典"?"特典":"—";
    }
    static string EpisodeNumber(Job job){
        if(job.ExtraLabel!=null)return job.ExtraLabel;
        if(job.Origin!=JobOrigin.ManualMagnet)return job.Episode.ToString("00");
        if(job.SelectedEpisode is not (null or "—"))return job.SelectedEpisode;
        if(job.FileName.Length>0){
            string label=SelectionNumber([job.FileName]);
            if(label!="—")return label;
        }
        if(job.SelectedEpisode=="—")return HalfNumber(job.Name+".mkv")??"—";

        if(!job.Title.EndsWith(" · 1 集",StringComparison.Ordinal))return "合集";
        return SelectionNumber([job.Name+".mkv"]);
    }
    internal static string DisplaySeries(Job job){
        if(job.Origin!=JobOrigin.ManualMagnet)return job.Name;
        // Keep the original release in Title and never rename the save folder.
        var rest=job.Name;
        var suffix=System.Text.RegularExpressions.Regex.Match(rest,@"\s+-\s+(?<n>[0-9]{1,4}(?:[.．]5)?)(?:v\d)?(?:话|話|集|回)?(?:\s*[\[(【（].*)?$");
        if(suffix.Success&&suffix.Index>0&&suffix.Groups["n"].Value.Replace('．','.').TrimStart('0')==EpisodeNumber(job).TrimStart('0'))
            rest=rest[..suffix.Index];
        // Strip a leading publisher only if a title remains, including quoted names.
        var title=System.Text.RegularExpressions.Regex.Replace(rest,@"^\s*[\[【][^\]】]{1,72}[\]】][\s_]*","");
        if(title.Any(char.IsLetterOrDigit))return title;
        return rest;
    }
    static string EpisodeCaption(Job job){
        string number=EpisodeNumber(job);
        return int.TryParse(number,out _)?$"第 {number} 集":number=="—"?"单文件":number;
    }
    record EpisodeNotice(string Key,string Hash,string Name,string Episode,string Status,string Detail,DateTime Time){
        internal string Summary=>$"{Name} · {Episode} · {Status}";
    }
    readonly List<EpisodeNotice> history=new();
    readonly Dictionary<string,EpisodeNotice> pendingNotices=new();
    readonly Dictionary<string,string> lastTransfer=new();
    long remindAfter;
    static string VersionOf(Job job){
        var group=DirectSpeeds.Group(job.Title);
        string title=job.Title.ReplaceLineEndings(" ").Trim();
        return group.Length>0?title:"字幕组未标注 · "+title;
    }
    void Record(Job job,string status,string detail,bool alert=false){
        if(quit||IsDisposed)return;
        var item=new EpisodeNotice(job.Key,job.Hash,DisplaySeries(job),EpisodeCaption(job),status,detail,DateTime.Now);
        history.Insert(0,item);
        if(history.Count>200)history.RemoveAt(history.Count-1);
        if(alert&&prefs.DesktopNotices){
            if(pendingNotices.Count==0)remindAfter=Environment.TickCount64+3000;
            pendingNotices[job.Key]=item;
        }
        if(noticeWindow!=null&&!refreshQueued){refreshQueued=true;BeginInvoke(()=>{refreshQueued=false;RefreshNotices();});}
    }
    readonly HashSet<string> announced=new();
    void NotifyFollow(HashSet<string> before){
        foreach(var job in state.Jobs.Values.Where(j=>!before.Contains(j.Key)&&IsFollowUpdate(j)))
            if(!DirectStore.All[IdOf(job.Key)].Dismissed.Contains(job.Episode))NewEpisode(job,job.ReleaseSource??"追番");
    }
    void NewEpisode(Job job,string source){
        if(job.Local||state.Blocked.Contains(IdOf(job.Key))||state.Jobs.GetValueOrDefault(job.Key)?.Hash!=job.Hash||
            state.ExternalJobs.ContainsKey(job.Hash)||!announced.Add(job.Key))return;
        Record(job,"发现新集",source+" · "+VersionOf(job),alert:true);
    }
    static string TransferLabel(Transfer t)=>t.state switch{
        "error"=>"下载失败","missingFiles"=>"文件缺失",
        "checkingDL" or "checkingUP" or "checkingResumeData"=>"正在校验",
        _ when t.progress>=1=>"已完成",
        "pausedDL" or "stoppedDL"=>"已暂停","queuedDL"=>"排队中",
        "metaDL" or "forcedMetaDL"=>"读取磁链","stalledDL"=>"等待节点",
        "downloading" or "forcedDL"=>"下载中",_=>""
    };
    bool observed;
    void ObserveTransfers(){
        var live=new HashSet<string>();
        foreach(var j in state.Jobs.Values){
            if(j.Local||state.ExternalJobs.ContainsKey(j.Hash))continue;
            live.Add(j.Hash);
            if(!tasks.TryGetValue(j.Hash,out var t)||!Own(j,t))continue;
            string label=TransferLabel(t);
            if(label.Length==0)continue;
            if(!observed&&label=="已完成"&&j.Origin!=JobOrigin.Bilingual){
                lastTransfer[j.Hash]=label;
                continue;
            }
            if(label=="已暂停"&&PackHoldStore.Held.Contains(j.Hash))label="等待前一组";
            if(j.Origin==JobOrigin.Bilingual){
                var original=state.Jobs.GetValueOrDefault(IdOf(j.Key)+"-"+j.Episode);
                if(original!=null&&label is "下载失败" or "文件缺失"){
                    if(lastTransfer.GetValueOrDefault(j.Hash)!=label&&observed)
                        EditionNotice(original,j,"双语下载失败，保留原版");
                    lastTransfer[j.Hash]=label;
                    continue;
                }
                label=label=="已完成"?"双语已下载，待核验":"双语 · "+label;
            }
            if(lastTransfer.GetValueOrDefault(j.Hash)==label)continue;
            lastTransfer[j.Hash]=label;
            Record(j,label,VersionOf(j));
        }
        foreach(var hash in lastTransfer.Keys.Where(h=>!live.Contains(h)).ToArray())lastTransfer.Remove(hash);
        observed=true;
    }
    void EditionNotice(Job old,Job next,string phase){
        if(!editionEvents.Add((next.Hash,phase)))return;
        if(phase=="已升级简日双语")lastTransfer[next.Hash]="已完成";
        Record(next,phase,VersionOf(old)+" → "+VersionOf(next),alert:phase=="已升级简日双语");
    }
    readonly HashSet<(string,string)> editionEvents=new();
    QuietUpdate? quietUpdate;
    long nextQuietUpdate;
    void ShowUpdates(){
        long now=Environment.TickCount64;
        if(pendingNotices.Count==0||now<remindAfter)return;
        var first=pendingNotices.Values.MaxBy(n=>n.Time)!;
        int count=pendingNotices.Count;
        pendingNotices.Clear();
        // Never replay suppressed alerts. The history remains available from either menu.
        if(!prefs.DesktopNotices||!tray.Visible||quit||IsDisposed||testing||now<nextQuietUpdate||
            noticeWindow!=null||quietUpdate is {IsDisposed:false}||!Activity.CanShowUpdate())return;
        string label=first.Status=="发现新集"?"新集更新":first.Status;
        string more=count>1?$" · 另有 {count-1} 条":"";
        nextQuietUpdate=now+30000;
        quietUpdate=new QuietUpdate($"{label} · {first.Episode}{more}",first.Name);
        quietUpdate.Present(Screen.FromControl(this).WorkingArea);
    }
    internal static string FloatStatus(IEnumerable<Transfer> owned,bool syncing,bool failed,bool paused,bool planned){
        if(owned.Any(t=>t.state is "error" or "missingFiles"))return "下载失败";
        if(syncing)return "正在同步";
        if(failed)return "同步异常";
        if(owned.Any(t=>Receiving(t)&&t.dlspeed>0))return "下载中";
        if(owned.Any(t=>Receiving(t)||t.state=="stalledDL"&&t.progress<1))return "等待数据";
        if(paused)return "已暂停";
        if(planned||owned.Any(t=>t.progress<1&&t.state is "queuedDL" or "metaDL" or "forcedMetaDL" or "checkingDL"))return "排队中";
        return owned.Any(t=>t.progress<1&&Stopped(t))?"已暂停":"";
    }
}
