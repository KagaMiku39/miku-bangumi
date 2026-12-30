partial class Desk {
    bool CanUpgrade(DirectSubscription sub,Job old)=>
        prefs.UpgradeBilingual&&!PausedQueue&&sub.Baseline>=0&&!state.Blocked.Contains(sub.Id)&&
        old.Origin==JobOrigin.AutoFollow&&!old.Local&&old.MainVideo==null&&old.ExtraLabel==null&&
        old.Episode>0&&old.Key==sub.Id+"-"+old.Episode&&!sub.Dismissed.Contains(old.Episode)&&
        !SimplifiedDual(old.Title)&&!state.ExternalJobs.ContainsKey(old.Hash)&&
        !state.DirectAddIntents.ContainsKey(old.Key)&&!state.EditionBackups.ContainsKey(old.Hash)&&
        // Terminal outcomes of automatic speed trials. Manual jobs are excluded by Origin.
        state.DirectSwitches.GetValueOrDefault(old.Key) is null or {Phase:DirectSwitchPhase.KeptOriginal or DirectSwitchPhase.Switched};
    (string Group,int Episode) DualGroup(DirectSubscription sub)=>state.Jobs.Values
        .Where(j=>j.Key.StartsWith(sub.Id+"-")&&!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash)&&
            j.Origin is JobOrigin.AutoFollow or JobOrigin.Bilingual&&SimplifiedDual(j.Title))
        .OrderByDescending(j=>j.Episode).Select(j=>(Group:DirectSpeeds.Group(j.Title),j.Episode))
        .FirstOrDefault(x=>x.Group.Length>0,(Group:"",Episode:0));
    bool HealthyDual(DirectRelease r)=>r.Seeders>=5&&!(speeds.Estimate(r)<prefs.SimplifiedFloor);
    DirectRelease? PreferredDual(IEnumerable<DirectRelease> rows,string group){
        var dual=rows.Where(r=>r.Source=="NYAA"&&r.Seeders>0&&!r.Sidecar&&!r.CrossVersion&&
            r.Score is >=200 and <300&&SimplifiedDual(r.Title)&&!HasCredits(r.Title)&&
            Feed.Analyze(r.Title).episode==r.Episode&&r.Episode>0).ToArray();
        if(dual.Length==0)return null;
        var healthy=dual.Where(HealthyDual).ToArray();
        var aligned=healthy.Where(r=>group.Length>0&&DirectSpeeds.Group(r.Title)==group).ToArray();
        return BestDirectRelease(aligned.Length>0?aligned:healthy.Length>0?healthy:dual);
    }
    DirectRelease FollowRelease(DirectSubscription sub,IEnumerable<DirectRelease> rows)=>
        (prefs.UpgradeBilingual?PreferredDual(rows,DualGroup(sub).Group):null)??BestDirectRelease(rows);
    DirectRelease? UpgradeCandidate(IEnumerable<DirectRelease> rows,string group)=>
        PreferredDual(rows.Where(r=>!DirectSwitchPolicy.Used(state,tasks.Values,r.Hash)&&!state.EditionBackups.ContainsKey(r.Hash)),group);
    void ConsiderBilingual(DirectSubscription sub,List<DirectRelease> rows,List<(DirectSubscription,DirectRelease)> pending){
        var (group,anchor)=DualGroup(sub);
        foreach(var episode in rows.GroupBy(r=>r.Episode).OrderByDescending(g=>g.Key)){
            string key=sub.Id+"-"+episode.Key;
            if(!state.Jobs.TryGetValue(key,out var old)||!CanUpgrade(sub,old)||state.Jobs.ContainsKey(EditionKey(key)))continue;
            var pick=UpgradeCandidate(episode,group);
            if(pick==null)continue;
            pending.Add((sub,pick));
            if(episode.Key>anchor&&DirectSpeeds.Group(pick.Title) is {Length:>0} chosen){
                group=chosen;anchor=episode.Key;
            }
        }
    }
    // Keep broad history results out of the normal new-episode selection.
    async Task<int> UpgradeHistory(List<(DirectSubscription Sub,List<DirectRelease> Rows)> checks,int revision){
        var pending=new List<(DirectSubscription,DirectRelease)>();
        foreach(var (sub,rows) in checks){
            if(quit||working||PausedQueue||revision!=pauseRevision||DirectPlanStore.Data.Active)return 0;
            var eligible=state.Jobs.Values.Where(j=>CanUpgrade(sub,j)&&!state.Jobs.ContainsKey(EditionKey(j.Key))&&
                tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&t.progress>=1).ToArray();
            if(eligible.Length==0)continue;
            var merged=rows;
            if(eligible.Any(j=>UpgradeCandidate(rows.Where(r=>r.Episode==j.Episode),"") is not {} pick||!HealthyDual(pick))){
                try{merged=MergeReleases(rows.Concat((await LookupEpisodes(sub,0,true)).Rows));}
                catch(Exception ex){Sync.Note("双语回查 · "+Sync.Explain(ex));}
            }
            if(revision!=pauseRevision)return 0;
            var completed=eligible.Select(j=>j.Episode).ToHashSet();
            ConsiderBilingual(sub,merged.Where(r=>completed.Contains(r.Episode)).ToList(),pending);
        }
        return await StageBilingual(pending);
    }
}
