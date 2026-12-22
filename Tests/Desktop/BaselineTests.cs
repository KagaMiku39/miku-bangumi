partial class Desk {
    internal void ExerciseBaselineTimeout(DirectAddQb qb){
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>5000)throw new TimeoutException();}while(directWorking||working);
        }
        void Sync(){var task=SyncDirect();Pump();task.GetAwaiter().GetResult();}
        static string Hash(int episode)=>episode.ToString("x40");
        DirectRelease Release(string title,int episode){
            string hash=Hash(episode);
            return new("测试",title,hash,"","magnet:?xt=urn:btih:"+hash,episode,350,400000000,40);
        }
        void Reset(string id,string title,DirectSubscription sub){
            DirectStore.All.Clear();state.Jobs.Clear();state.Blocked.Clear();state.DirectAddIntents.Clear();
            state.DownloadsPaused=false;DirectPlanStore.Data.Active=false;
            prefs.Resume.Clear();prefs.LatestOnly.Clear();
            DirectStore.All[id]=sub;qb.Tasks.Clear();qb.AddHashes.Clear();qb.AcceptThenTimeout=false;qb.DropBeforeAccept=0;
            initialFollowCheck=true;
        }
        ShowInTaskbar=false;Opacity=0;Show();
        try{
            // A per-source timeout is reported as "暂时不可用"; rows from the
            // other sources can be non-empty yet incomplete.
            string id="830000101",title="基线超时测试";
            var sub=new DirectSubscription{Id=id,Title=title,Baseline=-1,IncludeCurrent=true};
            Reset(id,title,sub);
            const string partialError="动漫花园 暂时不可用";
            SearchResult reply=new(Enumerable.Range(9,4).Select(n=>Release(title+" 第"+n+"集",n)).ToList(),partialError);
            LookupEpisodes=(_,_,_)=>Task.FromResult(reply);
            Sync();
            DesktopTests.Check(sub.Baseline==-1&&sub.LastError==partialError&&sub.EmptyBaselineChecks==0&&
                state.Jobs.Count==0&&state.DirectAddIntents.Count==0&&qb.AddHashes.Count==0,
                "timed-out partial rows do not finalize a positive baseline or add a job");
            reply=new(Enumerable.Range(9,3).Select(n=>Release(title+" 第"+n+"集",n)).ToList(),"");
            sub.LastAttemptUtc=DateTime.UtcNow.AddSeconds(-30);
            Sync();
            DesktopTests.Check(sub.Baseline==11&&sub.LastError==""&&
                state.Jobs.TryGetValue(id+"-11",out var current)&&current.Hash==Hash(11)&&
                qb.AddHashes.SequenceEqual([Hash(11)])&&qb.Tasks.Count==1&&!state.Jobs.ContainsKey(id+"-12"),
                "complete baseline 11 follows its current episode instead of sticking at 12");
            reply=new(Enumerable.Range(9,4).Select(n=>Release(title+" 第"+n+"集",n)).ToList(),"");
            sub.LastAttemptUtc=DateTime.MinValue;
            Sync();
            DesktopTests.Check(sub.Baseline==11&&state.Jobs.ContainsKey(id+"-12")&&
                qb.AddHashes.SequenceEqual([Hash(11),Hash(12)])&&qb.Tasks.Count==2&&
                !state.Jobs.ContainsKey(id+"-9")&&!state.Jobs.ContainsKey(id+"-10"),
                "new episode 12 is followed once the complete baseline is established at 11");

            // A partial source failure after a baseline must trigger an early retry;
            // otherwise the next new episode can wait a full 15-minute interval.
            string id3="830000103",title3="部分来源重试测试";
            var retrySub=new DirectSubscription{Id=id3,Title=title3,Baseline=11,IncludeCurrent=false,LastAttemptUtc=DateTime.UtcNow.AddMinutes(-20)};
            Reset(id3,title3,retrySub);
            reply=new(Enumerable.Range(9,3).Select(n=>Release(title3+" 第"+n+"集",n)).ToList(),"蜜柑计划 暂时不可用");
            Sync();
            DesktopTests.Check(retrySub.LastError=="蜜柑计划 暂时不可用"&&
                retrySub.LastAttemptUtc>DateTime.UtcNow.AddSeconds(-10)&&state.Jobs.Count==0&&qb.AddHashes.Count==0,
                "partial source failure after baseline records an early retry without adding an old episode");
            retrySub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
            reply=new(Enumerable.Range(9,4).Select(n=>Release(title3+" 第"+n+"集",n)).ToList(),"");
            Sync();
            DesktopTests.Check(retrySub.LastError==""&&state.Jobs.ContainsKey(id3+"-12")&&
                qb.AddHashes.SequenceEqual([Hash(12)]),
                "two-minute retry after a partial failure picks up the newly released episode");

            // Clean empty results keep their original separated three-check
            // confirmation; a timed-out partial result must not count as one.
            string id2="830000102",title2="基线空结果测试";
            var emptySub=new DirectSubscription{Id=id2,Title=title2,Baseline=-1,IncludeCurrent=true};
            Reset(id2,title2,emptySub);
            reply=new([], "");
            Sync();
            DesktopTests.Check(emptySub.Baseline==-1&&emptySub.EmptyBaselineChecks==1&&qb.AddHashes.Count==0,
                "clean empty result starts observation instead of confirming baseline zero");
            reply=new([],"动漫花园 暂时不可用");
            emptySub.LastAttemptUtc=DateTime.UtcNow.AddSeconds(-30);
            Sync();
            DesktopTests.Check(emptySub.Baseline==-1&&emptySub.EmptyBaselineChecks==1&&
                emptySub.LastError=="动漫花园 暂时不可用",
                "timeout during empty observation does not count toward baseline zero");
            reply=new([], "");
            emptySub.LastAttemptUtc=DateTime.UtcNow.AddSeconds(-30);
            emptySub.LastEmptyBaselineUtc=DateTime.UtcNow.AddSeconds(-21);
            Sync();
            DesktopTests.Check(emptySub.Baseline==-1&&emptySub.EmptyBaselineChecks==2,
                "second separated clean empty still waits for the observation window");
            emptySub.FirstEmptyBaselineUtc=DateTime.UtcNow.AddMinutes(-3);
            emptySub.LastEmptyBaselineUtc=DateTime.UtcNow.AddSeconds(-21);
            emptySub.LastAttemptUtc=DateTime.UtcNow.AddSeconds(-30);
            Sync();
            DesktopTests.Check(emptySub.Baseline==0&&emptySub.EmptyBaselineChecks==3&&
                emptySub.LastError==""&&qb.AddHashes.Count==0&&state.Jobs.Count==0,
                "third separated clean empty confirms baseline zero");
        }finally{Hide();}
    }
}
