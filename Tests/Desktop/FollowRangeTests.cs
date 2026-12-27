partial class Desk {
    internal void CheckFollowRange(Phase54Qb qb,ReceiptFilter filter){
        static void Check(bool ok,string what)=>DownloadReliabilityTests.Expect(ok,what);
        static DirectRelease Row(DirectSubscription s,int n)=>P54Row(s.Title+" 第"+n+"集 [1080p][简体]",
            P54Hash(s.Id+"-"+n),"AnimeGarden",n,300,100L<<20,3);
        void Reset(){
            P54ResetDesk(qb);prefs.AutoSync=true;prefs.MikanEnabled=false;prefs.UpgradeBilingual=false;
            filter.Hide=filter.WrongFolder=false;
        }
        DirectSubscription Follow(string id,int baseline,bool current=true)=>
            DirectStore.All[id]=new(){Id=id,Title="追更测试"+id,Baseline=baseline,IncludeCurrent=current};
        void Auto(){
            foreach(var sub in DirectStore.All.Values)sub.LastAttemptUtc=DateTime.MinValue;
            P54PumpTask(SyncDirect(),"range sync");
        }
        void Manual()=>P54PumpTask(RefreshAll(),"range manual sync");
        bool Has(DirectSubscription sub,int n)=>state.Jobs.ContainsKey(sub.Id+"-"+n);
        Reset();
        var a=Follow("824771001",1);
        var b=Follow("824771002",0);
        var c=Follow("824771003",3,false);
        c.Dismissed.Add(4);
        var d=Follow("824771004",1);
        prefs.LatestOnly.Add(d.Id);
        int pass=0;
        LookupEpisodes=(sub,after,deep)=>{
            int[] ns=pass==0?[5]:deep?[1,2,3,4,5]:[5];
            return Task.FromResult(new SearchResult(ns.Select(n=>Row(sub,n)).ToList(),""));
        };
        Auto();
        Check(state.Jobs.Count==4&&a.LastError.Length>0&&b.LastError.Length>0&&c.LastError==""&&d.LastError=="",
            "only missing in-range episodes stay pending after a sparse reply");
        pass++;Auto();Auto();
        Check(Has(a,1)&&Has(a,3)&&Has(b,1)&&Has(b,4)&&!Has(c,3)&&!Has(c,4)&&!Has(d,1)&&
            state.Jobs.Count==12&&qb.AddAccepted.Distinct().Count()==12&&qb.AddAttempts.Count==12,
            "different shows recover their own first and middle gaps once without crossing boundaries");
        Check(State.Read().Jobs.Count==12&&DirectStore.All.Values.All(s=>s.LastError=="")&&a.Dismissed.Count==0,
            "recovered jobs persist without inventing dismissals");
        LookupEpisodes=(sub,_,_)=>Task.FromResult(new SearchResult([Row(sub,3)],""));
        Manual();
        Check(!Has(d,3),"latest only does not step backwards when the feed loses the last episode");
        Reset();
        var f=Follow("824771006",1);
        LookupEpisodes=(s,_,_)=>Task.FromResult(new SearchResult([Row(s,1),Row(s,3)],""));
        Manual();
        Check(Has(f,1)&&Has(f,3)&&f.LastError.Length>0,"manual catch-up includes the configured starting episode and preserves an unresolved gap");
        LookupEpisodes=(s,after,deep)=>Task.FromResult(new SearchResult(deep?[Row(s,2)]:[Row(s,3)],""));
        Manual();
        Check(Has(f,2)&&f.LastError=="","manual retry uses a backfill for an earlier hole");
        Reset();
        var g=Follow("824771007",1);
        LookupEpisodes=(s,_,_)=>Task.FromResult(new SearchResult([Row(s,1)],""));
        filter.Hide=true;Auto();filter.Hide=false;
        LookupEpisodes=(s,_,_)=>Task.FromResult(new SearchResult([],"站点暂不可用"));
        Manual();
        Check(Has(g,1)&&state.DirectAddIntents.Count==0&&qb.AddAttempts.Count==1&&g.LastError.Length>0,
            "manual retry recognizes an accepted receipt even during an index outage");
        Reset();
        var h=Follow("824771008",3,false);
        LookupEpisodes=(s,_,_)=>Task.FromResult(new SearchResult([Row(s,4)],""));
        qb.DropBeforeAcceptOnce.Add(Row(h,4).Hash);Auto();h.Dismissed.Add(4);Auto();
        Check(!Has(h,4)&&qb.AddAttempts.Count==1,"a dismissed pending auto add is never replayed");
        Reset();
        var i=Follow("824771009",2,false);
        state.DownloadsPaused=true;Auto();
        Check(qb.AddAttempts.Count==0,"a global pause keeps in-range jobs stopped");
        state.DownloadsPaused=false;
        DirectPlanStore.Data.Active=true;
        DirectPlanStore.Data.Queue=[new(){SubscriptionId=i.Id,Episode=4}];
        try{Auto();Check(!Has(i,4),"a planned episode is reserved against auto follow");}
        finally{DirectPlanStore.Data.Active=false;DirectPlanStore.Data.Queue.Clear();}
        Reset();
        var gold=new AliasIndex("824771010","黄金神威 第5期");
        var midnight=new AliasIndex("824771011","午夜的倾心旋律");
        Check(gold.Analyze("黄金神威 S05E12 [1080p][简体]").episode==12&&
            gold.Analyze("黄金神威 S04E12 [1080p][简体]").episode==0&&
            gold.Analyze("黄金神威 - 12 [1080p][简体]").episode==0,
            "season five accepts its own season only");
        Check(midnight.Analyze("午夜的倾心旋律 / Mayonaka Heart Tune Part 2 - 12 [1080p][简体]").episode==0&&
            midnight.Analyze("午夜的倾心旋律 / Mayonaka Heart Tune Cour 2 - 12 [1080p][简体]").episode==0&&
            midnight.Analyze("午夜的倾心旋律 / Mayonaka Heart Tune P2 - 12 [1080p][简体]").episode==0,
            "alternate name cannot hide a contradictory part or cour");
        CheckSeedChain();
        var plain=P54Row("测试 - 12 [1080p][简体]",P54Hash("plain"),"NYAA",12,300,400L<<20,10);
        var packaged=plain with{Title="测试 - 12 [1080p][简繁内封]",Hash=P54Hash("packaged"),Score=308};
        var dual=plain with{Title="测试 - 12 [1080p][简日双语]",Hash=P54Hash("dual"),Score=200};
        Check(InitialUtility(packaged)==InitialUtility(plain)&&DirectUtility(packaged)==DirectUtility(plain),
            "a packaging label alone cannot improve either ranking");
        Check(BestDirectRelease([packaged,dual])==dual&&BestDirectRelease([dual,plain])==dual,
            "prefer explicit simplified Japanese subtitles when all other evidence is equal");
    }
    void CheckSeedChain(){
        const string info="d6:lengthi100e4:name5:a.mkv12:piece lengthi100e6:pieces20:12345678901234567890e";
        var valid=System.Text.Encoding.ASCII.GetBytes("d4:info"+info+"e");
        var hash=TorrentGuard.Local(valid).Hash;
        var qb=new SeedAddQb{SeedAddHash=hash,SeedAddFolder=Path.Combine(Host.Root,"三级回退")};
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        var sub=new DirectSubscription{Id="824771012",Title="三级回退",Baseline=0};
        DirectStore.All[sub.Id]=sub;
        using var server=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        server.Start();
        using var end=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        int requests=0;
        var responder=Task.Run(async()=>{
            try{
                while(!end.IsCancellationRequested){
                    using var socket=await server.AcceptTcpClientAsync(end.Token);
                    var stream=socket.GetStream();
                    using var reader=new StreamReader(stream,leaveOpen:true);
                    string? line=await reader.ReadLineAsync(end.Token);
                    while(await reader.ReadLineAsync(end.Token) is {Length:>0}){}
                    requests++;
                    byte[] body=line?.Contains("/ok.torrent")==true?valid:"broken"u8.ToArray();
                    var headers=System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(headers,end.Token);await stream.WriteAsync(body,end.Token);
                }
            }catch(OperationCanceledException){}
        });
        DirectRelease Release(string key,int seeds,string name)=>new("NYAA","三级回退 - 01 [1080p][简中]",key,
            $"http://{server.LocalEndpoint}/{name}.torrent","",1,300,100,seeds);
        var bad=Release(new string('c',40),80,"bad");
        var second=Release(new string('d',40),40,"bad2");
        var good=Release(hash,10,"ok");
        try{P54PumpTask(desk.AddDirectReleases(sub,[bad],JobOrigin.DirectSelection,alternatives:[bad,second,second,good]),"two invalid seeds");}
        finally{end.Cancel();responder.GetAwaiter().GetResult();}
        DownloadReliabilityTests.Expect(requests==3&&qb.AddHashes.SequenceEqual([hash])&&
            desk.state.Jobs.GetValueOrDefault(sub.Id+"-1")?.Hash==hash,"two corrupt metadata replies cannot starve the third valid release");
    }
}
