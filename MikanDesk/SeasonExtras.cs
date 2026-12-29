using System.Text.RegularExpressions;

partial class Desk {
    static readonly Regex BonusMarker=new(
        @"(?ix)(?:\[|【|\s-\s)(?:(?<kind>OVA|OAD|SP|特典|特别篇|特別篇|(?:NC)?OP(?:[_ ]?ED)?|(?:NC)?ED)[ _.-]*(?<num>\d{0,2})|(?:第\s*|EP?\s*)?(?<half>[0-9]{1,3}\.5)(?:话|話|集|回)?(?:v[0-9])?(?:/NCOPED_[0-9]{1,2})?)(?:\]|】|(?=\s|$))",
        RegexOptions.CultureInvariant);
    internal static (string Label,int Score)? ExtraTag(AliasIndex index,string title){
        if(title.Length>512)return null;
        title=title.Normalize(System.Text.NormalizationForm.FormKC);
        var m=BonusMarker.Match(title);
        if(!m.Success||m.NextMatch().Success||!index.MatchesStem(title[..m.Index]))return null;
        string half=m.Groups["half"].Value,kind=m.Groups["kind"].Value.ToUpperInvariant().Replace("_","").Replace(" ","");
        bool music=kind.Contains("OP")||kind.EndsWith("ED",StringComparison.Ordinal);
        string tag=half!=""?int.Parse(half[..^2])+".5":kind+m.Groups["num"].Value.TrimStart('0');
        // Reuse the episode classifier for season, language and resolution only.
        // A music-only extra does not require subtitles. Never publish the dummy episode.
        string suffix=title[(m.Index+m.Length)..];
        // A separate number identifies the bonus, e.g. [OVA][01].
        var track=Regex.Match(suffix,@"\[([0-9]{1,2})\]");
        if(kind.Length>0&&track.Success&&m.Groups["num"].Length==0){
            tag+=track.Groups[1].Value.TrimStart('0');
            suffix=suffix.Remove(track.Index,track.Length);
        }
        if(Regex.IsMatch(suffix,@"(?i)(?:[\[【(]|第|\bEP?|S\d{1,2}E|\s-\s)\s*\d{1,3}(?=v\d|[\s\]】)话話集]|$)"))return null;
        string normalized=title[..m.Index]+"[01]"+suffix;
        if(music)normalized=normalized.Replace("无字幕","").Replace("無字幕","")+" [CHS]";
        var a=index.Analyze(normalized);
        return a.episode==1?(tag,a.score):null;
    }
    internal static bool HasExtra(State s,string id,string label,AliasIndex index){
        string prefix=id+"-extra-";
        if(s.Jobs.ContainsKey(prefix+label))return true;
        // Old [OVA][01] releases used the bare OVA key. Match the saved title
        // so a different hash for the same track cannot queue a second copy.
        string bare=label.TrimEnd("0123456789".ToCharArray());
        if(bare!=label&&s.Jobs.TryGetValue(prefix+bare,out var old)&&
            !string.IsNullOrEmpty(old.Title)&&ExtraTag(index,old.Title)?.Label==label)return true;
        // Older jobs retained leading zeros on fractional episode labels.
        return label.EndsWith(".5",StringComparison.Ordinal)&&
            s.Jobs.Keys.Any(k=>k.StartsWith(prefix,StringComparison.Ordinal)&&k[prefix.Length..].TrimStart('0')==label.TrimStart('0'));
    }
    bool ConfirmExtras(DirectSubscription sub){
        using var f=Dialog("补充下载",464,178);
        Say(f,sub.Title,24,12,416,34,true);
        Say(f,"最新集完成后补特典、片头和片尾？",24,55,416,35);
        Command(f,"取消",168,116,112,f.Close);
        Command(f,"补充下载",292,116,148,()=>f.DialogResult=DialogResult.OK,true);
        ScaleDialog(f);if(testing)f.Opacity=0;
        return f.ShowDialog(this)==DialogResult.OK;
    }
    internal static bool MainReady(Job? j){
        if(j?.MainVideo is not {Length:>0} relative||Path.IsPathRooted(relative)||!IsVideo(relative))return false;
        if(relative.Replace('\\','/').Split('/').Any(part=>part is "" or "." or ".."||part.Contains(':')))return false;
        var path=Path.GetFullPath(Path.Combine(j.Folder,relative));
        return path.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)&&
            path.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(j.Folder))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&File.Exists(path);
    }
    internal static int ExtraOrder(string? label)=>label==null?0:
        label.StartsWith("OP")||label.StartsWith("NCOP")?2:
        label.StartsWith("ED")||label.StartsWith("NCED")?3:1;
    internal static bool LatestComplete(string id,int end,State s,IReadOnlyDictionary<string,Transfer> list){
        if(end is <1 or >1899||s.Blocked.Contains(id))return false;
        string key=id+"-"+end;
        return s.Jobs.TryGetValue(key,out var j)&&j.Episode==end&&!j.Local&&!s.ExternalJobs.ContainsKey(j.Hash)&&
            !s.Jobs.Values.Any(x=>x.Episode>end&&x.Key.StartsWith(id+"-",StringComparison.Ordinal))&&
            s.DirectSwitches.GetValueOrDefault(key)?.Pending()!=true&&list.TryGetValue(j.Hash,out var t)&&Same(j.Folder,t.save_path)&&
            t.state is not ("error" or "missingFiles" or "checkingDL" or "checkingUP" or "checkingResumeData")&&
            (t.progress>=1||MainReady(j));
    }
    void ScheduleExtras(string id,int latest){
        int end=Math.Max(latest,state.Jobs.Values.Where(j=>IdOf(j.Key)==id).Select(j=>j.Episode).DefaultIfEmpty().Max());
        if(end>0&&state.Jobs.ContainsKey(id+"-"+end))state.ExtrasAfter[id]=end;
    }
    internal Func<AliasIndex,string,CancellationToken,Task<List<DirectRelease>>> LookupExtras=
        (index,query,token)=>NyaaReleases(index,query+" 1080p",token,true);
    bool extrasRunning;
    readonly Dictionary<string,long> extrasRetry=new();
    async Task FillExtras(){
        if(extrasRunning||Paused||quit||busy||working||switchRunning||directPlanning||directWorking||state.ExtrasAfter.Count==0)return;
        extrasRunning=true;
        string id="";
        try{
            var pair=state.ExtrasAfter.FirstOrDefault(x=>extrasRetry.GetValueOrDefault(x.Key)<=Environment.TickCount64&&
                LatestComplete(x.Key,x.Value,state,tasks));
            if(pair.Key==null)return;
            id=pair.Key;
            extrasRetry[id]=Environment.TickCount64+300000;
            var first=state.Jobs[id+"-"+pair.Value];
            string root=Host.Root;
            bool Allowed()=>!Paused&&!quit&&!busy&&!working&&!directWorking&&!switchRunning&&!directPlanning&&root==Host.Root&&
                state.ExtrasAfter.GetValueOrDefault(id)==pair.Value&&LatestComplete(id,pair.Value,state,tasks);
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(18));
            var index=await DirectAliases.Resolve(id,first.Name,timeout.Token,BangumiInfo.GetForAliases);
            var query=SearchName(index,DirectQuery(first.Name));

            if(!Allowed())return;
            var credits=state.Jobs.Values.Where(j=>IdOf(j.Key)==id&&j.Episode>0&&j.Episode<=pair.Value&&HasCredits(j.Title)&&j.MainVideo==null).ToArray();
            bool waiting=false;
            foreach(var j in credits){
                if(!tasks.TryGetValue(j.Hash,out var q)||q.progress<1||!Own(j,q)||q.state is "error" or "missingFiles"){waiting=true;continue;}
                if(!Allowed()||!directSubmission.Wait(0))return;
                try{
                    var meta=TorrentGuard.Inspect(await File.ReadAllBytesAsync(Downloader.Cache(j.Hash),timeout.Token),j.Hash);
                    var main=EpisodeFiles(new("NYAA",j.Title,j.Hash,"","",j.Episode,0,0),meta.Files)!.Single(IsVideo);
                    var files=meta.Files.Where(x=>IsVideo(x)&&x!=main).ToArray();
                    if(files.Length==0)continue;
                    var saved=j with{MainVideo=main,ExtraFiles=files};
                    if(!Allowed()||!MainReady(saved)||state.Jobs.GetValueOrDefault(j.Key)!=j)return;
                    var live=(await client.List()).SingleOrDefault(x=>x.hash==j.Hash);
                    if(!Allowed()||live==null||!Own(j,live)||live.progress<1||live.state is "error" or "missingFiles")return;
                    await client.EnableExtras(j.Hash,files);
                    state.Jobs[j.Key]=saved;state.Save();
                    if(Allowed())await client.Start(j.Hash);
                    Sync.Note($"正片已完成 · {j.Name} 第 {j.Episode} 集 · 补片头片尾");
                }finally{directSubmission.Release();}
            }
            if(!Allowed())return;
            var rows=await LookupExtras(index,query,timeout.Token);
            foreach(var group in rows.Where(x=>x.Seeders>0&&x.Size is >0 and <=2147483648).GroupBy(x=>x.ExtraLabel)){
                var r=group.OrderByDescending(InitialUtility).First();
                string key=id+"-extra-"+r.ExtraLabel;
                if(HasExtra(state,id,r.ExtraLabel!,index)||DirectSwitchPolicy.Used(state,tasks.Values,r.Hash))continue;
                if(!Allowed())return;
                byte[] seed=await DirectHttp.GetByteArrayAsync(r.TorrentUrl,timeout.Token);
                var meta=TorrentGuard.Inspect(seed,r.Hash);
                if(meta.Size>2147483648||meta.Files.Count(IsVideo)!=1||
                    meta.Files.Any(x=>!IsVideo(x)&&Path.GetExtension(x).ToLowerInvariant() is not (".srt" or ".ass" or ".ssa")))continue;
                string folder=Path.Combine(root,Feed.FolderName(first.Name),"特典",r.ExtraLabel!);
                if(!Allowed()||!directSubmission.Wait(0))return;
                try{
                    if(!EmptyTarget(folder)||DirectSwitchPolicy.Used(state,(await client.List()),r.Hash))continue;
                    if(!Allowed())return;
                    await client.Add(seed,folder,r.Hash,stopped:true);
                    state.Jobs[key]=new Job(key,first.Name,0,r.Title,r.Hash,folder,Size:meta.Size,Origin:JobOrigin.Supplement){ExtraLabel=r.ExtraLabel};
                    state.Save();
                    if(Allowed())await client.Start(r.Hash);
                    Sync.Note($"补充下载 · {first.Name} · {r.ExtraLabel}");
                }finally{directSubmission.Release();}
            }
            if(!waiting&&Allowed()){state.ExtrasAfter.Remove(id);state.Save();extrasRetry.Remove(id);}
        }catch(Exception e){Sync.Note("补充下载稍后重试 · "+Sync.Explain(e));}
        finally{extrasRunning=false;}
    }
}
