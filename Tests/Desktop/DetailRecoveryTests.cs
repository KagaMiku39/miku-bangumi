partial class Desk {
    void CheckCandidateReceipt(DirectAddQb qb){
        string hash=new('d',40);
        var sub=new DirectSubscription{Id="840000023",Title="回执测试"};
        var series=new Series(sub.Id,"示例",sub.Title);
        string key=sub.Id+"-2";
        state.Choices[key]=new PendingEntry(series,new Entry("回执测试 02",hash,"https://example.invalid/test",2,1,400000000,"test"));
        var culture=System.Globalization.CultureInfo.CurrentCulture;
        try{
            System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("th-TH");
            using var page=System.Text.Json.JsonDocument.Parse("""
                {"data":[{"id":1,"subject_id":1,"type":0,"sort":1,"airdate":"2024-04-01"}]}
                """);
            DesktopTests.Check(BangumiInfo.ParseBroadcasts(page.RootElement,1).Single().Date==new DateOnly(2024,4,1),
                "REQ-084 API dates remain Gregorian on a Buddhist calendar");
        }finally{System.Globalization.CultureInfo.CurrentCulture=culture;}
        Broadcast Item(int n)=>new("bgm:"+n,n,n==0?"特别篇 1":"","",null);
        DesktopTests.Check(!BangumiInfo.CompleteRun([Item(1),Item(2),Item(4)],3)&&
            BangumiInfo.CompleteRun([Item(13),Item(14),Item(15),Item(0)],3),"REQ-084 a gap cannot certify a complete season");
        var catalog=new Catalogue(sub){Dates=[Item(0)]};
        var initial=catalog.Merge([],BestDirectRelease);
        DesktopTests.Check(catalog.Merge(initial,BestDirectRelease).Count==1,"REQ-084 repeat merge retains one special");
        var ep=Episodes().Single(e=>e.Key==key);
        var folder=state.FolderFor(series);
        int before=qb.AddHashes.Count;
        qb.Tasks.Add(new Transfer(hash,"测试","stoppedDL",0,0,"",Path.Combine(Host.Root,"另一部"),300));
        var wrong=QueueEpisode(sub,ep,new Catalogue(sub),default);
        bool rejected=false;
        try{StreamPump(wrong);}catch(InvalidOperationException){rejected=true;}
        DesktopTests.Check(rejected&&!state.Jobs.ContainsKey(key)&&state.Choices.ContainsKey(key),"REQ-084 reject candidate receipt from another folder");
        qb.Tasks[^1]=qb.Tasks[^1] with{save_path=folder};
        var job=new Job(key,sub.Title,2,ep.Title,hash,folder);
        StreamPump(SubmitCandidate(job,()=>Task.FromException(new TimeoutException())));
        DesktopTests.Check(State.Read().Choices[key].Entry.Hash==hash,"REQ-084 receipt timeout reconciles accepted hash with durable candidate");
        var recovered=QueueEpisode(sub,ep,new Catalogue(sub),default);
        StreamPump(recovered);
        DesktopTests.Check(recovered.Result.Hash==hash&&state.Jobs.ContainsKey(key)&&!state.Choices.ContainsKey(key)&&
            qb.AddHashes.Count==before&&Stopped(qb.Tasks[^1]),"REQ-084 accepted Mikan candidate is reattached without add or start");
    }
}
