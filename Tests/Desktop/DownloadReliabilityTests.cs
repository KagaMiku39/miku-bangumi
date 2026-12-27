using System.Text.Json;

// Run the desktop project with -p:StartupObject=DownloadReliabilityTests.
// Optional first argument: a local folder of previously captured public replies.
// Never connect to an installed engine or read user state.
static class DownloadReliabilityTests {
    static int failed;
    internal static void Expect(bool ok,string label){
        Console.WriteLine((ok?"PASS ":"FAIL ")+label);
        if(!ok)failed++;
    }
    [STAThread]
    static int Main(string[] args){
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        string root=Directory.CreateTempSubdirectory("Miku-Download-").FullName;
        Directory.SetCurrentDirectory(root);
        foreach(var file in Directory.GetFiles(AppContext.BaseDirectory,"miku*.*"))
            if(Path.GetExtension(file) is ".jpg" or ".ico")File.Copy(file,Path.GetFileName(file));
        File.WriteAllText("library.path",Path.Combine(root,"Anime"));
        Host.Configure();
        var qb=new Phase54Qb();
        var filter=new ReceiptFilter(qb);
        using var http=new HttpClient(filter){BaseAddress=new Uri("http://fake.invalid/")};
        var watch=System.Diagnostics.Stopwatch.StartNew();
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.Opacity=0;desk.ShowInTaskbar=false;desk.Show();Application.DoEvents();
        Console.WriteLine($"Isolated empty window through first message pump: {watch.ElapsedMilliseconds} ms");
        desk.CheckDownloadRecovery(qb,filter);
        desk.CheckFollowRange(qb,filter);
        desk.CheckTitleRecovery(qb,args.FirstOrDefault());
        desk.CheckFirstEpisodeMetadata();
        return failed==0?0:1;
    }
}

sealed class ReceiptFilter(Phase54Qb qb):DelegatingHandler(qb){
    internal bool Hide,WrongFolder;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        var reply=await base.SendAsync(request,token);
        if(request.RequestUri!.AbsolutePath=="/torrents/info"&&(Hide||WrongFolder)){
            reply.Dispose();
            return new(){Content=new StringContent(Hide?"[]":JsonSerializer.Serialize(qb.Tasks.Select(t=>t with{save_path=Path.Combine(Host.Root,"foreign")})))};
        }
        return reply;
    }
}

partial class Desk {
    internal void CheckFirstEpisodeMetadata(){
        const string info="d5:filesld6:lengthi100e4:pathl6:01.mkveed6:lengthi20e4:pathl12:x[Fonts].zipeee4:name4:show12:piece lengthi100e6:pieces40:1111111111111111111111111111111111111111e";
        var data=System.Text.Encoding.ASCII.GetBytes("d4:info"+info+"e");
        string hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(info)));
        var paths=TorrentGuard.Inspect(data,hash,selective:true).Files;
        var qb=new SeedAddQb{SeedAddHash=hash,SeedAddFolder=Path.Combine(Host.Root,"example"),AcceptThenTimeout=true,
            Files=paths.Select((s,i)=>new SeedAddQb.FileRow{Name=s,Index=i}).ToList()};
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        var engine=new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask);
        using var desk=new Desk(engine);
        var sub=new DirectSubscription{Id="820100012",Title="合成首集",Baseline=1};
        var release=new DirectRelease("NYAA","测试 [01]",hash,"","",1,300,120);
        var intent=new DirectAddIntent(sub.Id+"-1",sub.Id,sub.Title,release,qb.SeedAddFolder,JobOrigin.AutoFollow,false,false,false,true,true);
        desk.state.DirectAddIntents[intent.Key]=intent;desk.state.Save();
        try{P54PumpTask(desk.SendDirectAdd(intent,data,false),"selection timeout");}catch(TaskCanceledException){}
        desk.state.DownloadsPaused=true;
        var paused=desk.ReconcileDirectAdd(sub,intent,()=>false);
        P54PumpTask(paused,"paused receipt");
        DownloadReliabilityTests.Expect(!paused.Result&&Stopped(qb.Tasks.Single())&&desk.state.DirectAddIntents.ContainsKey(intent.Key),
            "a first pending automatic selection cannot bypass a global pause");
        desk.state.DownloadsPaused=false;
        var recovery=desk.ReconcileDirectAdd(sub,intent,()=>false);
        P54PumpTask(recovery,"first episode selection receipt");
        DownloadReliabilityTests.Expect(recovery.Result&&qb.AddHashes.Count==1&&qb.Tasks.Single().state=="downloading"&&
            qb.Files.Single(x=>TorrentGuard.FontArchive(x.Name)).Priority==0,"lost first-episode receipt must still exclude the font archive before start");
        bool preview=false;
        try{
            var read=engine.PreviewMagnet(hash,Host.Root,default);
            P54PumpTask(read,"magnet preview");
            preview=TorrentGuard.Local(read.Result).Files.Count(IsVideo)==1;
        }catch(InvalidDataException){}
        DownloadReliabilityTests.Expect(preview,"same first episode opens via the cached magnet and manual file picker");
        bool rejected=false;
        try{TorrentGuard.Validate(data,hash);}catch(InvalidDataException){rejected=true;}
        DownloadReliabilityTests.Expect(rejected,"regular unfiltered download cannot include the font archive");
        var plain=intent with{Key=sub.Id+"-2",Release=release with{Hash=new string('a',40),Episode=2},StartAfterAdd=false};
        desk.state.DirectAddIntents[plain.Key]=plain;
        qb.Tasks.Add(qb.Tasks.Single() with{hash=plain.Release.Hash});
        var found=desk.ReconcileDirectAdd(sub,plain,()=>false);
        P54PumpTask(found,"plain accepted torrent without cache");
        DownloadReliabilityTests.Expect(found.Result&&qb.AddHashes.Count==1,
            "an accepted non-selective task can be reconciled without the seed cache");
        const string one="d6:lengthi100e4:name5:a.mkv12:piece lengthi100e6:pieces20:12345678901234567890e";
        var payload=System.Text.Encoding.ASCII.GetBytes("d4:info"+one+"e");
        qb.SeedAddHash=TorrentGuard.Local(payload).Hash;
        qb.Files=null;
        qb.SeedAddFolder=Path.Combine(Host.Root,"foreign");
        var wrong=plain with{Release=plain.Release with{Hash=qb.SeedAddHash}};
        bool refused=false;
        try{P54PumpTask(desk.SendDirectAdd(wrong,payload,false),"seed receipt directory");}
        catch(InvalidDataException){refused=true;}
        DownloadReliabilityTests.Expect(refused&&qb.Tasks.Any(t=>t.hash==qb.SeedAddHash&&t.save_path==qb.SeedAddFolder),
            "a torrent receipt for a different directory cannot commit or remove the foreign task");
    }
    internal void CheckTitleRecovery(Phase54Qb qb,string? snapshots){
        static void Check(bool ok,string label)=>DownloadReliabilityTests.Expect(ok,label);
        const string id="832378926",shortName="乱世千金 倪亚‧利斯顿";
        const string full="乱世千金倪亚‧利斯顿转生为娇弱千金的弑神武人华丽无双录";
        const string roman="Kyouran Reijou Nia Liston";
        var nia=new AliasIndex(id,shortName,new(){VerifiedAnime=true,Id=624085,NameCn=full,Name="凶乱令嬢ニア・リストン 病弱令嬢に転生した神殺しの武人の華麗なる無双録"});
        const string mageTitle="被流放的超能附魔师讴歌随心所欲的第二人生";
        var mage=new AliasIndex("810014786",mageTitle,new(){VerifiedAnime=true,Id=625799,NameCn="被放逐的作弊赋予魔术师享受随心所欲的第二人生。",
            Name="追放されたチート付与魔術師は気ままなセカンドライフを謳歌する。",MatchedAlias="被流放的开挂魔术师讴歌随心所欲第二人生"});
        const string alt="被放逐的作弊赋予魔法师享受随心所欲的第二人生。~不只是武器，我还能赋予万物「强化点数」，且能照我的意思随时解除，其他人没问题吗？~";
        const string candidate="[喵萌奶茶屋&LoliHouse] "+alt+" / Chii Fuyo - 12 [WebRip 1080p HEVC-10bit AAC][简繁日内封字幕][END]";
        const string old="[Nix-Raws] 被放逐的作弊赋予魔术师享受随心所欲的第二人生 / Tsuihou Sareta Cheat Fuyo Majutsushi wa Kimama na S01E12 [CR WEB-DL 1080p AVC AAC][简繁内封]";
        string Release(int ep,string suffix=roman)=>$"[Prejudice-Studio] {full} {suffix} - {ep:00} [B-Intl WEB-DL 1080P AVC 8Bit AAC MKV][简繁内封]";
        Check(Feed.Analyze(Release(1)).episode==1&&nia.Analyze(Release(1))==(1,308)&&nia.Analyze(Release(12))==(12,308),"verified Chinese title with unseparated romanization keeps 01 and 12");
        const string traditional="[ANi] 亂世千金倪亞．利斯頓轉生為嬌弱千金的弒神武人華麗無雙錄 - 12 [1080P][CHT]";
        Check(nia.Analyze(traditional).episode==12,"traditional Chinese full title matches the same series");
        Check(new[]{"Gaiden","Another Story","Extra","Final","Side Story"}.All(x=>nia.Analyze(Release(12,roman+" "+x)).episode==0),
            "appended side-story and sequel tags do not turn into romanization");
        Check(new[]{"Season 2","S02","Movie","Part 2","OVA","Special","Short Story","外传","剧场版","总集篇","续篇","II"}.All(x=>nia.Analyze(Release(1,roman+" "+x)).episode==0)&&
            nia.Analyze(Release(1).Replace(full,full+"续作")).episode==0&&nia.Analyze(Release(1).Replace("01 [","01-12 [")).episode==0,
            "no sequel, recap, other title, batch or wrong season accepted");
        var job=new Job("810014786-12",mageTitle,12,old,new string('c',40),Host.Root,Origin:JobOrigin.AutoFollow);
        var prior=new Transfer(job.Hash,old,"stalledDL",.044,0,"",Host.Root,900000000,downloaded:50000000);
        Check(TranslatedKeyword(mage)=="被放逐的作弊赋予"&&TranslatedKeyword(nia)==null,"bounded translated-title lookup omits the disputed translation only for verified aliases");
        var better=P54Row(candidate,new string('a',40),"NYAA",12,212,684L<<20,74);
        var noSeeds=better with{Seeders=0};
        Check(DirectSwitchPolicy.Choose(job,prior,mage,[noSeeds],_=>0,_=>false,measuredTrial:true)==null&&
            SwitchMiss(job,new([noSeeds],""),_=>false).Contains("未报告做种")&&
            SwitchMiss(job,new([better],""),_=>true).Contains("已占用")&&
            SwitchMiss(job,new([better with{Hash=job.Hash}],""),_=>false).Contains("无不同哈希")&&
            SwitchMiss(job,new([],"超时"),_=>false).Contains("检索未完成"),
            "no trial for a zero-seed alternative and distinct diagnostics for unavailable, used and failed feeds");
        var malformed=CreateExactFeeds((idx,q,_)=>Task.FromResult(q==TranslatedKeyword(idx)
            ?new List<DirectRelease>{better}:ParseNyaa(idx,"<html/>"u8.ToArray())));
        var partial=SeasonSeeds(mage,DirectQuery(mageTitle),default,malformed);
        P54PumpTask(partial,"partial RSS");
        Check(partial.Result.Rows.Single()==better&&partial.Result.Error.Length>0,
            "invalid RSS preserves both the successful translated candidate and a retry signal");
        Check(mage.Analyze(candidate.Replace("魔法师","魔术师").Replace("作弊","作战")).episode==0,
            "a different long Chinese heading cannot rely on a one-character typo and a subtitle");
        Check(Feed.Analyze(candidate).episode==12&&mage.Analyze(candidate)==(12,212)&&
            DirectSwitchPolicy.Choose(job,prior,mage,[better],_=>0,_=>false,measuredTrial:true)==better,"2200344 passes identity and is eligible for a measured trial");
        Check(mage.Analyze(candidate.Replace("Chii Fuyo","Chii Fuyo S02")).episode==0&&
            mage.Analyze(candidate.Replace("第二人生","第三人生")).episode==0&&
            mage.Analyze(candidate.Replace("第二人生","第二人生外传")).episode==0&&
            DirectSwitchPolicy.Choose(job,prior,mage,[better with{Title=candidate.Replace(" - 12"," - 11")}],_=>0,_=>false,measuredTrial:true)==null,
            "conflicting season, episode and title never authorize a switch");
        if(snapshots!=null){
            var queries=new List<string>();
            var feeds=CreateExactFeeds((index,q,_)=>{
                queries.Add(q);
                string file=q switch{
                    "追放されたチート付与魔術 1080p"=>"mageSeed-nyaa.bin",
                    "被放逐的作弊赋予"=>"mageShort-nyaa.bin",
                    _=>throw new InvalidOperationException(q)
                };
                return Task.FromResult(ParseNyaa(index,File.ReadAllBytes(Path.Combine(snapshots,file))));
            });
            var season=SeasonSeeds(mage,DirectQuery(mageTitle),default,feeds);
            P54PumpTask(season,"translated query replay");
            var candidates=season.Result.Rows;
            var mainSites=new List<DirectRelease>();
            var niaSites=new List<DirectRelease>();
            var cached=SeasonSeeds(mage,DirectQuery(mageTitle),default,feeds);
            P54PumpTask(cached,"translated query cache");
            Check(queries.Count==2&&candidates.Count(r=>r.Episode==12)==3&&cached.Result.Rows.Count==candidates.Count,
                "season lookup issues two cached queries and retains three same-episode candidates");
            foreach(string file in Directory.EnumerateFiles(snapshots,"*.bin").Order()){
                string key=Path.GetFileNameWithoutExtension(file);
                var index=key.StartsWith("nia")?nia:mage;
                var bytes=File.ReadAllBytes(file);
                var parsed=key.Split('-').Last() switch{
                    "garden"=>ParseGarden(index,bytes),"dmhy"=>ParseDmhy(index,System.Text.Encoding.UTF8.GetString(bytes)),
                    "mikan"=>ParseMikan(index,bytes),"nyaa"=>ParseNyaa(index,bytes),_=>throw new InvalidDataException()
                };
                var filtered=MergeReleases(parsed);
                if(key.StartsWith("mage-"))mainSites.AddRange(filtered);
                if(key.StartsWith("nia-"))niaSites.AddRange(filtered);
                if(key=="niaHistory-garden"){
                    var selectable=ManualChoices(new(){Id=id,Title=shortName,Baseline=12},filtered,BestDirectRelease,false,false,_=>false);
                    Check(selectable.Select(x=>x.Episode).Order().SequenceEqual(Enumerable.Range(1,12)),
                        "original DSH Phase 56 fixture offers all twelve episodes");
                }
                if(key=="nia-nyaa"){
                    P54ResetDesk(qb);
                    var existing=DirectStore.All[id]=new(){Id=id,Title=shortName,Baseline=12};
                    state.Jobs[id+"-12"]=new(id+"-12",shortName,12,"[ANi] "+full+" - 12 [1080P][CHT]",new string('d',40),Host.Root,Origin:JobOrigin.DirectSelection);
                    var upgrades=new List<(DirectSubscription,DirectRelease)>();
                    ConsiderBilingual(existing,filtered,upgrades);
                    Check(filtered.Any(r=>r.Episode==12&&r.Score==308)&&upgrades.Count==0,"a simplified/traditional release is visible but not a Mandarin/Japanese upgrade");
                    var same=filtered.First(r=>r.Episode==12&&r.Score==308);
                    ConsiderBilingual(existing,[same with{Title=same.Title.Replace("简繁内封","简日双语"),Score=200}],upgrades);
                    Check(upgrades.Count==1,"a synthetic eligible simplified/Japanese control reaches upgrade staging");
                }
                foreach(var r in filtered.Where(r=>r.Episode==12&&r.Source=="NYAA"&&(key=="mageShort-nyaa"||key=="nia-nyaa"))){
                    string number=Path.GetFileNameWithoutExtension(r.TorrentUrl);
                    string meta=Path.Combine(snapshots,number+".meta");
                    if(!File.Exists(meta))continue;
                    try{
                        var details=TorrentGuard.Inspect(File.ReadAllBytes(meta),r.Hash,selective:true);
                        EpisodeFiles(r,details.Files);
                        Console.WriteLine($"Metadata {number} valid score={r.Score} video={details.Files.Count(IsVideo)}");
                    }catch(InvalidDataException e){Check(false,$"Metadata {number} rejected: {e.Message}");}
                }
                Console.WriteLine($"{key} parsed={parsed.Count} distinct={filtered.Count} ep={EpisodeSpan(filtered.Select(r=>r.Episode))} ep12={filtered.Count(r=>r.Episode==12)} 2200344={filtered.Any(r=>r.TorrentUrl.EndsWith("/2200344.torrent"))}");
            }
            foreach(var (title,siteRows) in new[]{("mage",mainSites),("nia",niaSites)}){
                var merged=MergeReleases(siteRows);
                var last=merged.Where(r=>r.Episode==12).ToList();
                Console.WriteLine($"Merged {title} {siteRows.Count} -> {merged.Count}, ep12={last.Count}");
                foreach(var row in last)Console.WriteLine($"  {row.Source} {row.Score} {row.Seeders} {row.Title.Split(']')[0]}]");
            }
            var best=DirectSwitchPolicy.Choose(job,prior,mage,candidates,_=>0,_=>false,measuredTrial:true);
            Check(best?.TorrentUrl.EndsWith("/2200344.torrent")==true,"measured ranking selects 2200344 from the captured replies");
            Console.WriteLine($"Measured trial choice {Path.GetFileNameWithoutExtension(best?.TorrentUrl)}");
            if(best!=null&&File.Exists(Path.Combine(snapshots,"2200344.meta"))){
                var trialRoot=Directory.CreateDirectory(Path.Combine(Host.Root,"test-trial")).FullName;
                job=job with{Folder=Directory.CreateDirectory(Path.Combine(trialRoot,"old")).FullName};
                prior=prior with{save_path=job.Folder};
                var simulated=new SeedAddQb{SeedAddHash=best.Hash,SeedAddFolder=DirectSwitchFiles.Folder(trialRoot,job,best.Hash)};
                simulated.Tasks.Add(prior);
                using var transport=new HttpClient(simulated){BaseAddress=new Uri("http://fake.invalid/")};
                var trialState=new State();trialState.Jobs[job.Key]=job;
                var engine=new DirectSwitchEngine(trialState,new DirectShadow(),new DirectSwitchFiles(Path.Combine(trialRoot,"journal")),
                    new Downloader(transport,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask),()=>{},Console.WriteLine);
                var data=File.ReadAllBytes(Path.Combine(snapshots,Path.GetFileNameWithoutExtension(best.TorrentUrl)+".meta"));
                P54PumpTask(engine.Submit(trialRoot,job,best,data,()=>true,t=>SourceTrial.Weak(t,0,3),0,3),"captured trial");
                Check(simulated.Tasks.Count==2&&trialState.Jobs[job.Key]==job&&trialState.DirectSwitches[job.Key].Phase==DirectSwitchPhase.Submitted,
                    "same-episode candidate accepted for trial, original task retained");
            }
        }
        P54ResetDesk(qb);prefs.AutoSync=true;
        var sub=DirectStore.All[id]=new(){Id=id,Title=shortName,Baseline=12};
        var feed=JsonSerializer.SerializeToUtf8Bytes(new{resources=Enumerable.Range(1,12).Select(i=>new{title=Release(i),type="动画",size=302094336,magnet="magnet:?xt=urn:btih:"+i.ToString("x40")})});
        var rows=ParseGarden(nia,feed);
        if(rows.Count>0){
            LookupEpisodes=(_,_,backfill)=>Task.FromResult(new SearchResult(backfill?rows:[],""));
            BeginInvoke(()=>{
                var picker=OwnedForms.Single(f=>f.Text=="选集下载");
                var buttons=picker.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<SoftButton>().ToArray();
                foreach(var b in buttons.Where(b=>b.Text is "第 1 集" or "第 12 集"))b.PerformClick();
                var submit=picker.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("下载所选"));
                if(submit.Enabled)submit.PerformClick();else picker.Close();
            });
            P54PumpTask(DownloadDirectAvailable([id],false,choose:true),"episode selection");
        }
        Check(rows.Count==12&&state.Jobs.Keys.ToHashSet().SetEquals([id+"-1",id+"-12"])&&qb.AddAttempts.Count==2&&
            qb.AcceptedMagnet.Values.All(m=>m.Contains("&tr=")),"picker submits 1 and 12 only with correct tracker-bearing receipts");
        P54ResetDesk(qb);
        var repair=DirectStore.All["821330005"]=new(){Id="821330005",Title="普通新番",Baseline=0};
        var first=P54Row("测试 [01]",new string('b',40),"AnimeGarden",1,300,400L<<20,40);
        LookupEpisodes=(_,after,backfill)=>Task.FromResult(new SearchResult(after==0?[first]:[],""));
        qb.DropBeforeAcceptOnce.Add(first.Hash);
        P54PumpTask(SyncDirect(),"first episode failure");
        Check(!repair.Dismissed.Contains(1)&&state.DirectAddIntents.Count==1,"failed first episode remains eligible for retry");
        repair.LastAttemptUtc=DateTime.MinValue;
        P54PumpTask(SyncDirect(),"first episode retry");
        Check(!repair.Dismissed.Contains(1)&&qb.AddAccepted.SequenceEqual([first.Hash])&&State.Read().Jobs.Count==1,"first episode retry commits only one task");
    }
    internal void CheckDownloadRecovery(Phase54Qb qb,ReceiptFilter filter){
        const string id="820100001",name="合成追番";
        static DirectRelease Row(int ep)=>P54Row(name+" 第"+ep+"集 [1080p][简体]",ep.ToString("x40"),"AnimeGarden",ep,300,400L<<20,20);
        static void Check(bool ok,string label)=>DownloadReliabilityTests.Expect(ok,label);
        int reads=0;
        SearchResult response=new([Row(4)],"");
        DirectSubscription Reset(){
            P54ResetDesk(qb);prefs.AutoSync=true;prefs.MikanEnabled=false;prefs.UpgradeBilingual=false;
            reads=0;filter.Hide=filter.WrongFolder=false;
            LookupEpisodes=(_,_,_)=>{reads++;return Task.FromResult(response);};
            return DirectStore.All[id]=new(){Id=id,Title=name,Baseline=3,IncludeCurrent=false};
        }
        void Auto()=>P54PumpTask(SyncDirect(),"auto");
        void Manual()=>P54PumpTask(RefreshAll(),"manual");
        bool rejected=false;
        try{ParseNyaa(new(id,name),"<html><body>Temporarily unavailable</body></html>"u8.ToArray());}
        catch(InvalidDataException){rejected=true;}
        Check(rejected,"non-feed HTML cannot count as a clean empty RSS response");
        Check(ParseNyaa(new(id,name),"<rss><channel/></rss>"u8.ToArray()).Count==0,"valid empty RSS still succeeds");
        var sub=Reset();
        prefs.AutoSync=false;prefs.Save();
        Auto();
        Check(!LibraryPrefs.Read().AutoSync&&reads==0&&qb.AddAttempts.Count==0,"saved auto-off prevents startup lookup and submission");
        sub=Reset();prefs.AutoSync=false;
        response=new([Row(1),Row(3),Row(4),Row(5),Row(6)],"");
        sub.Dismissed.Add(5);
        Manual();Manual();
        Check(qb.AddAccepted.SequenceEqual([Row(6).Hash,Row(4).Hash])&&!prefs.AutoSync,"manual catch-up adds all new episodes once, skips history and dismissed");
        sub=Reset();prefs.LatestOnly.Add(id);Manual();Manual();
        Check(qb.AddAccepted.SequenceEqual([Row(6).Hash]),"latest-only does not walk backwards");
        sub=Reset();response=new([Row(4)],"部分来源超时");Manual();
        Check(sub.LastError==response.Error&&state.Jobs.Count==1,"manual partial success keeps retry signal");
        initialFollowCheck=false;
        sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
        response=new([Row(4),Row(5)],"");Auto();
        Check(state.Jobs.Count==2&&sub.LastError=="","next automatic retry recovers missing episode");
        sub=Reset();response=new([Row(4)],"");filter.Hide=true;Auto();
        Check(!state.Jobs.Any()&&State.Read().DirectAddIntents.ContainsKey(id+"-4")&&qb.AddAttempts.Count==1,"HTTP OK without live magnet receipt stays pending");
        filter.Hide=false;sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);Auto();
        Check(state.Jobs.Count==1&&state.DirectAddIntents.Count==0&&qb.AddAttempts.Count==1,"delayed receipt reconciles without replay");
        sub=Reset();filter.WrongFolder=true;Auto();
        Check(state.Jobs.Count==0&&state.DirectAddIntents.Count==1,"same hash in a different folder is not adopted");
        sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);Auto();
        Check(sub.LastError.Length>0&&qb.AddAttempts.Count==1,"clean lookup cannot erase a failed receipt check");
        sub=Reset();
        // A local HTTP failure before creating the intent followed by a successful magnet.
        using(var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0)){
            listener.Start();
            var server=Task.Run(async()=>{
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
                using var socket=await listener.AcceptTcpClientAsync(timeout.Token);
                var stream=socket.GetStream();
                using var reader=new StreamReader(stream,leaveOpen:true);
                while(await reader.ReadLineAsync(timeout.Token) is {Length:>0}){}
                await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(),timeout.Token);
            });
            response=new([Row(4),Row(5) with{Source="NYAA",TorrentUrl=$"http://{listener.LocalEndpoint}/test.torrent",Magnet=""}],"");
            Auto();server.GetAwaiter().GetResult();
            Check(state.Jobs.ContainsKey(id+"-4")&&state.Jobs.Count==1&&sub.LastError.Length>0,"later add preserves earlier seed failure");
            sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
            response=new([Row(4),Row(5)],"");Auto();
            Check(state.Jobs.Count==2&&qb.AddAttempts.Count==2&&sub.LastError=="","retry adds only failed episode");
        }
        sub=Reset();
        var wait=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        LookupEpisodes=(_,_,_)=>wait.Task;
        var sync=SyncDirect();
        bool responsive=false;BeginInvoke(()=>responsive=true);Application.DoEvents();
        Check(responsive&&!sync.IsCompleted,"UI handles callbacks while search is stalled");
        prefs.AutoSync=false;wait.SetResult(new([Row(4)],""));P54PumpTask(sync,"switch off");
        Check(qb.AddAttempts.Count==0,"disabling auto-sync during a lookup prevents a late add");
        sub=Reset();response=new([Row(5)],"");Auto();
        sub.LastAttemptUtc=DateTime.MinValue;
        LookupEpisodes=(_,after,_)=>{
            var main=new SearchResult([Row(6)],"");
            return Task.FromResult(ReleaseCache.HasGaps(main,after)?new SearchResult([Row(4),Row(5),Row(6)],""):main);
        };
        Auto();
        Check(state.Jobs.Count==3&&state.Jobs.ContainsKey(id+"-4"),"an existing later episode cannot mask a post-subscription gap in alias search");
        sub=Reset();
        var intent=new DirectAddIntent(id+"-4",id,name,Row(4),Host.Root,JobOrigin.AutoFollow,false,false,false,false,false);
        state.DirectAddIntents[intent.Key]=intent;state.Save();state.Save();
        Check(DirectSwitchPolicy.Used(state,[],intent.Release.Hash),"a pending magnet is reserved against a competing switch");
        File.WriteAllText("state.json","{\"Jobs\":{},\"DirectAddIntents\":null}");
        Check(State.Read().DirectAddIntents.ContainsKey(intent.Key),"explicit null does not silently discard persisted add intent");
        File.WriteAllText("state.json","{\"Jobs\":{}}");
        Check(State.Read().DirectAddIntents.Count==0,"omitted old-version field still migrates");
    }
}
