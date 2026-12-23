static partial class DesktopTests {
    internal static void RunPackOrderCases(){
        const string show="300";
        Job J(int episode)=>new($"{show}-{episode}","测试番",episode,"",show+"-"+episode,"");
        var jobs=Enumerable.Range(1,15).Select(J).Append(new Job($"{show}-extra-18.5","测试番",0,"",show+"-extra","")).ToArray();
        var tasks=jobs.ToDictionary(j=>j.Hash,j=>new Transfer(j.Hash,j.Name,
            j.Episode is >=1 and <=4 or 0?"uploading":j.Episode==5?"downloading":j.Episode==6?"stalledDL":j.Episode<=12?"queuedDL":"queuedDL",
            j.Episode is >=1 and <=4 or 0?1:j.Episode==5?.5:j.Episode==6?.25:0,0,"","",1,
            priority:j.Episode==5?1:j.Episode==6?2:j.Episode==0?3:j.Episode));
        bool Own(Job j,Transfer t)=>j.Hash==t.hash;
        var levels=PackOrder.Progress(jobs,tasks,Own);
        Check(levels.Overall.Label=="整体进度"&&levels.Overall.Done==5&&levels.Overall.Total==16&&
            Math.Abs(levels.Overall.Fraction-5.75/16)<1e-9,"overall progress includes every task including supplement");
        Check(levels.Series?.Label=="本番进度"&&levels.Series.Done==5&&levels.Series.Total==16,
            "series progress summarises one show separately");
        Check(levels.Pack?.Label.Contains("第1–12集")==true&&levels.Pack.Done==4&&levels.Pack.Total==12&&
            Math.Abs(levels.Pack.Fraction-4.75/12)<1e-9,"12-episode pack progress excludes supplement and other packs");
        // Block-obedient manual ordering: different packs never interleave.
        string[] scrambled=Enumerable.Range(1,15).OrderBy(n=>(n*7)%15).Select(n=>show+"-"+n).ToArray();
        var blocks=QueuePriority.OrderShows(scrambled,jobs,scrambled.ToHashSet(),[(show,14,true)]);
        Check(blocks.SequenceEqual(new[]{14,13,15}.Concat(Enumerable.Range(1,12).Reverse()).Select(n=>show+"-"+n)),
            "manual descending order starts inside chosen 12-episode pack, then keeps later packs ordered");
        blocks=QueuePriority.OrderShows(scrambled,jobs,scrambled.ToHashSet(),[(show,4,false)]);
        Check(blocks.SequenceEqual(new[]{4,5,6,7,8,9,10,11,12,1,2,3,13,14,15}.Select(n=>show+"-"+n)),
            "manual ascending order starts inside chosen pack, then keeps packs sequential");

        // Pack barrier: only current pack may run, later packs are held and resumed in turn.
        var work=jobs.Where(j=>j.Episode is >0 and <=5||j.Episode is >=13 and <=15).Select(j=>j.Episode).ToArray();
        var state=work.ToDictionary(ep=>show+"-"+ep,ep=>new Transfer(show+"-"+ep,"测试番",
            ep<=3?"uploading":ep<=5?"downloading":ep==14?"stoppedDL":"queuedDL",ep<=3?1:.1,0,"","",1,priority:ep));
        var allJobs=work.Select(J).ToArray();
        var first=PackOrder.Schedule(allJobs,state,Own,new HashSet<string>(),true);
        Check(first.Pause.OrderBy(x=>x).SequenceEqual(new[]{"300-13","300-15"})&&first.Held.SetEquals(first.Pause)&&first.Resume.Length==0,
            "future pack tasks are held while the current pack is unfinished; user-paused task is not claimed");
        var held=first.Held;
        foreach(string hash in first.Pause)state[hash]=state[hash] with{state="stoppedDL"};
        var steady=PackOrder.Schedule(allJobs,state,Own,held,true);
        Check(steady.Pause.Length==0&&steady.Resume.Length==0&&steady.Held.SetEquals(held),"held future tasks stay held without repeated pause calls");
        foreach(string hash in state.Keys.Where(k=>int.Parse(k.Split('-')[1])<=5))state[hash]=state[hash] with{state="uploading",progress=1};
        var next=PackOrder.Schedule(allJobs,state,Own,held,true);
        Check(next.Held.Count==0&&next.Pause.Length==0&&next.Resume.SequenceEqual(new[]{"300-13","300-15"}),
            "next pack resumes automatically only after every task in the previous pack completes; user pause stays respected");
        var manual=PackOrder.Schedule(allJobs,state,Own,new HashSet<string>{"300-13"},false);
        Check(manual.Held.Count==0&&manual.Pause.Length==0&&manual.Resume.Contains("300-13"),
            "manual queue ordering releases automatic holds");
    }
}
