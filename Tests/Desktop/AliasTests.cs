using System.Net.Http;
using System.Text;
using System.Text.Json;

static partial class DesktopTests {
    static void RunAbsoluteSeasonCases(){
        const string calendar="野生的最终BOSS出现了 第2期";
        const string heading="[LoliHouse] 野生的大魔王出现了！ / 野生的最终BOSS出现了！ / Yasei no Last Boss ga Arawareta!";
        string Single(int ep)=>$"{heading} - {ep} [WebRip 1080p HEVC-10bit AAC][简繁内封字幕]"+(ep==24?"[END]":"");
        var index=new AliasIndex("804523001",calendar);
        string last=Single(24);
        Check(index.AnalyzeCandidate(Single(13)+"[END]").episode==0&&index.AnalyzeCandidate(last[..^5]).episode==0,
            "only the verified final episode carries the end tag");
        Check(index.AnalyzeCandidate(Single(13)).episode==13&&index.AnalyzeCandidate(last).episode==24,
            "calendar season two accepts verified absolute endpoints without a metadata lookup");
        Check(index.Analyze(last).episode==0&&!index.MatchesStem(heading)&&
            new AliasIndex("",calendar.Replace("2","3")).AnalyzeCandidate(last).episode==0&&
            new AliasIndex("","月光旅人 第2期").AnalyzeCandidate("月光旅人 - 24 [1080p][简中]").episode==0,
            "no inferred season for replacements, bare stems, other seasons or unrelated shows");
        string[] invalid=[Single(12),Single(25),last+"[S01]",last+"[Part 3]",last+"[外传]",
            last.Replace("大魔王","另一部"),last.Replace("1080p","2160p"),last.Replace(" - 24"," [13-24 合集]")];
        Check(invalid.All(t=>index.AnalyzeCandidate(t).episode==0),"reject conflicting aliases, seasons, batches and out-of-range releases");
        var sub=new DirectSubscription{Baseline=22,Dismissed=[23],IncludeCurrent=false};
        var rows=new[]{22,23,24,24}.Select(ep=>new DirectRelease("AnimeGarden",Single(ep),ep.ToString("x40"),"","",
            index.AnalyzeCandidate(Single(ep)).episode,300,1)).ToList();
        Check(Desk.SyncChoices(sub,rows,g=>g.First(),false,_=>false).Single().Episode==24&&
            Desk.SyncChoices(sub,rows,g=>g.First(),false,ep=>ep==24).Count==0&&sub.Baseline==22&&sub.Dismissed.SetEquals([23]),
            "absolute numbering preserves baseline and skips dismissed, duplicate and existing episodes");
    }
    static async Task RunTranslatedAliasCases(){
        RunAbsoluteSeasonCases();
        const string calendar="被流放的超能附魔师讴歌随心所欲的第二人生";
        const string official="被放逐的作弊赋予魔术师享受随心所欲的第二人生。";
        const string bangumiAlias="被流放的开挂魔术师讴歌随心所欲第二人生";
        const string jp="追放されたチート付与魔術師は気ままなセカンドライフを謳歌する。";
        const string release="[Nix-Raws] 被放逐的作弊赋予魔术师享受随心所欲的第二人生 / Tsuihou Sareta Cheat Fuyo Majutsushi wa Kimama na S01E12 [CR WEB-DL 1080p AVC AAC][简繁内封]";
        var tv=new{id=625799,type=2,name=jp,name_cn=official,platform="TV",
            infobox=new[]{new{key="别名",value=new[]{new{v="チー付与"},new{v=bangumiAlias}}}}};
        BangumiSubject? Search(string title,params object[] data)=>
            BangumiInfo.SelectSubject(title,JsonSerializer.SerializeToElement(data),out _);
        var match=Search(calendar,tv);
        Check(match?.Id==625799&&match.MatchedAlias==bangumiAlias&&!BangumiInfo.Matches(calendar,match)&&
            AliasIndex.MatchesSubject(calendar,match),"long verified Bangumi alias resolves translated calendar title");
        var index=new AliasIndex("810014786",calendar,match);
        var officialQuery=Desk.DirectQuery(official);
        Check(index.Analyze(release)==(12,308)&&index.Alternate(calendar)==Desk.DirectQuery(jp)&&
            index.Alternates(calendar).Contains(officialQuery)&&new AliasIndex("810014786",calendar).Analyze(release).episode==0,
            "resolved translated title accepts real release and queries its verified official names");
        string aliasPath="translated-bangumi-alias.json";
        var persisted=await new AliasCache(aliasPath).Resolve("810014786",calendar,default,(_,_)=>Task.FromResult<BangumiSubject?>(match));
        var reloaded=await new AliasCache(aliasPath).Resolve("810014786",calendar,default,(_,_)=>throw new Exception("unexpected cache miss"));
        Check(reloaded.Analyze(release)==(12,308)&&reloaded.Alternates(calendar).SequenceEqual(index.Alternates(calendar)),
            "translated verified alias survives persisted cache reload");
        var unrelated=tv with{id=700002,infobox=new[]{new{key="别名",value=new[]{new{v="被流放的转生重骑士用游戏知识开无双"}}}}};
        var partial=tv with{id=700003,infobox=new[]{new{key="别名",value=new[]{new{v="被流放的开挂魔术师"}}}}};
        Check(Search(calendar,unrelated)==null&&Search(calendar,partial)==null,
            "fuzzy Bangumi aliases reject merely related titles and short prefixes");
        Check(Search(calendar,tv,tv with{id=700004})==null&&
            Search(calendar+" 第二季",tv)==null&&Search(calendar,tv with{name=jp+" 第2期"})==null&&
            Search(calendar,tv with{infobox=new[]{new{key="原作",value=new[]{new{v=bangumiAlias}}}}})==null,
            "ambiguous, season-shifted, sequel and non-alias fuzzy candidates fail closed");
        var gate=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> calls=[];
        var cache=new ReleaseCache((_,query)=>{
            calls.Add(query);
            if(query==calendar)return gate.Task;
            return Task.FromResult(query==officialQuery
                ?new SearchResult([new("NYAA",release,new string('a',40),"","",12,300,100)],"")
                :new SearchResult([],""));
        },()=>0);
        var pending=cache.Find(index,calendar,0,default);
        await Task.Delay(25);
        bool officialStarted=calls.Contains(officialQuery);
        gate.TrySetResult(new([],""));
        var result=await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Check(officialStarted&&result.Rows.Any(r=>r.Episode==12),
            "verified official Chinese title starts while translated primary is pending");
        int before=calls.Count;
        await cache.Get(index,calendar,default);
        cache.Expire("unrelated");
        await cache.Get(index,calendar,default);
        Check(calls.Count==before,"REQ-086 unrelated title keeps warm cache");
        cache.Expire(index.Id);
        await cache.Get(index,calendar,default);
        Check(calls.Count==before+1,"REQ-086 immediate sync queries again inside TTL");
        int reads=0;
        var waiting=new TaskCompletionSource<byte[]>();
        var feeds=new PublicRssCache(_=>{reads++;return waiting.Task;},()=>0);
        const string foreignUrl="https://nyaa.si/?page=rss&q=translated&c=1_0&f=0";
        var first=feeds.Get(foreignUrl,default,index.Id);
        feeds.ExpireTitle(index.Id);
        var second=feeds.Get(foreignUrl,default,index.Id);
        waiting.SetResult([42]);
        await Task.WhenAll(first,second);
        feeds.ExpireTitle("unrelated");
        await feeds.Get(foreignUrl,default,index.Id);
        Check(reads==1,"REQ-086 preserve pending translated feed across refresh");
        feeds.ExpireTitle(index.Id);
        await feeds.Get(foreignUrl,default,index.Id);
        Check(reads==2,"REQ-086 translated URL expires by show even when query differs");
        await feeds.Get(foreignUrl,default,"shared");
        feeds.ExpireTitle(index.Id);
        await feeds.Get(foreignUrl,default,index.Id);
        feeds.ExpireTitle("shared");
        await feeds.Get(foreignUrl,default,"shared");
        Check(reads==4,"REQ-086 two titles retain independent refresh of the same translated URL");
    }
    static void CheckJoinedTitle(AliasIndex index,string full){
        const string roman="Kyouran Reijou Nia Liston";
        const string traditional="亂世千金倪亞．利斯頓轉生為嬌弱千金的弒神武人華麗無雙錄";
        string Title(int ep,string suffix=roman)=>$"[Prejudice-Studio] {full} {suffix} - {ep:00} [B-Intl WEB-DL 1080P AVC 8Bit AAC MKV][简繁内封]";
        List<DirectRelease> Rows(string title,AliasIndex? source=null){
            string item=$"<item><title>{title}</title><link>https://nyaa.si/download/1.torrent</link><infoHash>{new string('a',40)}</infoHash><seeders>50</seeders></item>";
            return Desk.ParseNyaa(source??index,Encoding.UTF8.GetBytes("<rss>"+item+"</rss>"));
        }
        string release=Title(12);
        Check(Feed.Analyze(release).episode==12,"episode 12 survives feed parsing");
        var rows=Rows(release);
        Check(rows is [{Episode:12,Score:308}],"REQ-014 verified joined title survives candidate filtering");
        Check(Rows(Title(1)).Single().Episode==1&&Rows(Title(11)).Single().Episode==11&&
            Rows(release.Replace(" "+roman,roman)).Single().Episode==12&&
            Rows(release.Replace("简繁内封","CHS")).Single().Score==300,"joined titles retain actual episode and Chinese tier");
        Check(Rows(release.Replace(full,traditional).Replace("简繁内封","CHT")).Single().Score==100&&
            Rows(Title(12,"").Replace(full,traditional)).Single().Episode==12,"traditional full title with or without transliteration");
        Check(new[]{"Season 2","S02","II","Part 2","Movie","OVA","Special","Gaiden","Extra","Another Story","外传","剧场版"}
            .All(x=>Rows(Title(12,roman+" "+x)).Count==0)&&Rows(Title(12,"Another Series")).Count==0&&
            Rows(Title(12,"S02"+roman)).Count==0,"joined title rejects sequels, wrong suffix and season");
        Check(Rows(release.Replace(full,"乱世千金 倪亚‧利斯顿")).Count==0&&
            Rows(release.Replace("千金的","千金之")).Count==0&&Rows(release,new AliasIndex("81",full)).Count==0&&
            Rows(release.Replace("12 [","11-12 [")).Count==0&&Rows(release.Replace("1080P","2160P")).Count==0&&
            Rows(release.Replace("简繁内封","ENG")).Count==0,"no short, fuzzy, unverified, batch, high resolution or raw fallback");
        string hash=new('c',40);
        string html=$"""<tr><td class="title"><a href="/topics/view/3">{release}</a></td><td><a href="magnet:?xt=urn:btih:{hash}"></a></td></tr>""";
        var garden=JsonSerializer.SerializeToUtf8Bytes(new{resources=new[]{new{type="动画",title=release,size=1000,magnet="magnet:?xt=urn:btih:"+hash}}});
        Check(Desk.ParseGarden(index,garden).Single().Episode==12&&Desk.ParseDmhy(index,html).Single().Episode==12,
            "JSON and HTML sources share the joined candidate rule");
        const string other="完全不同的作品标题";
        var verified=new AliasIndex("82",other,new(){Id=815,VerifiedAnime=true,Name="別の作品",NameCn=other},["Other Work"]);
        Check(verified.AnalyzeCandidate(Title(12,"Other Work").Replace(full,other)).episode==12&&
            verified.AnalyzeCandidate(release.Replace(full,other)).episode==0&&
            verified.AnalyzeCandidate(Title(12,"Other Work Extra").Replace(full,other)).episode==0,
            "only the same subject can supply an exact Latin alias");
        string prior=$"[组] {full} - 12 [1080p][繁]";
        var job=new Job("81-12",full,12,prior,new string('b',40),Host.Root,Origin:JobOrigin.AutoFollow);
        var task=new Transfer(job.Hash,prior,"stalledDL",0,0,"",Host.Root,1000);
        DirectRelease? Pick(DirectRelease row)=>DirectSwitchPolicy.Choose(job,task,index,[row],_=>0,_=>false,measuredTrial:true);
        Check(Pick(rows[0] with{Title=release.Replace(roman,"/ "+roman)})!=null&&Pick(rows[0])==null&&
            Pick(rows[0] with{Title=Title(11)})==null&&Rows(release.Replace("简繁内封","简日双语")).Count==0,
            "joined discovery cannot authorize source switching or bilingual upgrade");
    }
    static async Task RunShortTitleCases(){
        const string shortName="和没有信徒的女神一起攻略异世界",detail="和没有信徒的女神大人一起攻略异世界";
        const string cover="https://i0.hdslb.com/bfs/new_dyn/same.jpg";
        string Card(string value)=>$"<img data-src='{cover}'><p class='title_cn'>{value}</p>".Replace('\'','"');
        var shortIndex=new AliasIndex("123",shortName);
        Check(YucCalendar.DetailedName(Card(detail),cover)==detail&&
            YucCalendar.DetailedName(Card(detail)+Card(shortName),cover)==null,"unique calendar detail only");
        Check(shortIndex.WithDetail(detail).Alternate(shortName)!=null&&
            shortIndex.WithDetail(detail.Replace("大人","2"))==shortIndex&&shortIndex.WithDetail(detail+" 第二季")==shortIndex,
            "detail expansion rejects series changes and extra digits");
        const string nia="乱世千金 倪亚‧利斯顿",council="脑洞学生会";
        const string full="乱世千金倪亚‧利斯顿转生为娇弱千金的弑神武人华丽无双录";
        const string jp="凶乱令嬢ニア・リストン 病弱令嬢に転生した神殺しの武人の華麗なる無双録";
        var tv=new{id=624085,type=2,name=jp,name_cn=full,platform="TV"};
        var other=new{id=554779,type=2,name="生徒会にも穴はある！",name_cn="学生会也有洞！",
            infobox=new[]{new{key="别名",value=new[]{new{v="脑洞学生会！"}}}}};
        static BangumiSubject? Search(string title,params object[] data)=>
            BangumiInfo.SelectSubject(title,JsonSerializer.SerializeToElement(data),out _);
        var first=Search(nia,tv with{id=1,type=1},tv with{id=2,name_cn=nia+" 迷你动画"},tv,tv);
        var second=Search(council,other,other with{id=3,name="生徒会にも穴はある！アニメCM"});
        Check(first?.Id==tv.id&&second?.Id==other.id&&!BangumiInfo.Matches(nia,first)&&
            !BangumiInfo.Matches(council,second),"search-only prefix and official alias cannot authorize details");
        Check(Search(nia,tv,tv with{id=3,name_cn=nia+"另一部作品"})==null&&
            Search(council,other,other with{id=2})==null&&Search(nia,tv with{id=0})==null&&
            Search(council,other with{type=1})==null,"reject ambiguous, invalid and non-animation candidates");
        Check(Search("乱世千金",tv)==null&&Search("倪亚·利斯顿转生",tv)==null&&
            Search(council,other with{infobox=[new{key="原作",value=new[]{new{v=council}}}]})==null&&
            Search(council,other with{infobox=[new{key="别名",value=new[]{new{v=council+" 动画CM"}}}]})==null,
            "no short prefixes, infixes, other infobox fields or partial aliases");
        Check(new[]{" 第二季","2"," II"," Part 2","外传","剧场版"," S02"," 迷你动画"}.All(suffix=>
            Search(nia,tv with{name_cn=full+suffix})==null&&Search(nia,tv with{name=jp+suffix})==null),
            "season, sequel or short film in either name prevents expansion");
        var exact=tv with{id=9,name_cn=nia};
        Check(Search(nia,tv,exact)?.Id==9&&Search(nia,exact,exact with{id=8})==null,
            "unique exact identity wins and ambiguous exact identities fail closed");
        var incomplete=new{other.id,other.type,other.name,other.name_cn,platform="TV"};
        var noBox=BangumiInfo.SelectSubject(council,JsonSerializer.SerializeToElement(new[]{incomplete}),out var candidate);
        Check(noBox==null&&candidate!=null&&
            BangumiInfo.ConfirmAlias(council,candidate,JsonSerializer.SerializeToElement(other with{id=7}))==null&&
            BangumiInfo.ConfirmAlias(council,candidate,JsonSerializer.SerializeToElement(other with{type=1}))==null&&
            BangumiInfo.ConfirmAlias(council,candidate,JsonSerializer.SerializeToElement(other))?.Id==other.id,
            "missing infobox needs the same animation ID, names and explicit alias in detail");
        BangumiInfo.SelectSubject(council,JsonSerializer.SerializeToElement(new[]{incomplete,incomplete with{id=7}}),out candidate);
        Check(candidate==null,"do not guess which missing infobox to request");
        foreach(string title in new[]{"FX战士久留美","某暗部的少女共栖","名侦探光之美少女"}){
            var match=Search(title,new{id=1,type=2,name_cn=title},new{id=2,type=2,name_cn=title+" 第二季"});
            Check(match?.Id==1&&BangumiInfo.Matches(title,match),"exact calendar identity retained "+title);
        }
        foreach(var (title,subject,release,queries) in new[]{
            (nia,first,$"[组] {full.Replace('‧','·')} / Kyouran Reijou Nia Liston - 10 [WebRip 1080p][简繁日内封字幕]",
                new[]{"凶乱令嬢ニア・リストン","乱世千金倪亚"}),
            (council,second,"[组] 学生会也有洞！ / Seitokai ni mo Ana wa Aru！ [10][1080P][简繁内封]",
                new[]{"生徒会にも穴はある","学生会也有洞"})
        }){
            string path="short-"+subject!.Id+".json";
            var index=await new AliasCache(path).Resolve("81",title,default,(_,_)=>Task.FromResult<BangumiSubject?>(subject));
            var hit=await new AliasCache(path).Resolve("81",title,default,(_,_)=>throw new Exception("unexpected cache miss"));
            Check(index.Id=="81"&&hit.Version==index.Version&&hit.Alternates(title).SequenceEqual(queries)&&
                hit.Analyze(release).episode==10&&new AliasIndex("81",title).Analyze(release).episode==0,
                "cold and persisted aliases recognize full bilingual release "+title);
            if(title==nia){
                CheckJoinedTitle(hit,full);
                var slow=await new AliasCache("slow-"+subject.Id+".json").Resolve("81",title,default,async(_,_)=>{
                    await Task.Delay(2300);
                    return subject;
                });
                Check(slow.Alternates(title).SequenceEqual(queries),
                    "verified metadata slower than two seconds still resolves aliases");
            }
            List<string> calls=[];
            var feeds=new ReleaseCache((_,query)=>{
                calls.Add(query);
                int episode=query==title?3:query==queries[0]?1:2;
                return Task.FromResult(new SearchResult([new("NYAA",release,episode.ToString("x40"),"","",episode,300,1)],""));
            },()=>0);
            var filled=await feeds.Find(hit,title,0,default);
            bool verifiedAlias=title==council;
            Check(filled.Rows.Count==3&&calls.SequenceEqual(verifiedAlias?[title,queries[1],queries[0]]:[title,..queries]),"verified Chinese alias runs alongside primary "+title);
            calls.Clear();
            var empty=new ReleaseCache((_,query)=>{
                calls.Add(query);
                return Task.FromResult(query==title?new SearchResult([],""):filled);
            },()=>0);
            var recovered=await empty.Find(hit,title,0,default);
            Check(recovered.Rows.Count==3&&calls.SequenceEqual([title,queries[verifiedAlias?1:0]]),"empty primary stops after complete verified result "+title);
            if(verifiedAlias){
                const string tagged="【喵萌奶茶屋】★10月新番★[学生会也有洞 / Seitokai ni mo Ana wa Aru!][11][1080p][简日双语]";
                Check(index.Analyze(tagged)==(11,200)&&index.Analyze(tagged.Replace("10月新番","第二季")).episode==0&&
                    index.Analyze(tagged.Replace("1080p","2160p")).episode==0,"seasonal badge is not part of title; season and resolution stay strict");
                var bare=new DirectRelease("AnimeGarden",release,new string('a',40),"","magnet:?xt=urn:btih:test",11,300,400L<<20);
                var dual=new DirectRelease("NYAA",tagged,new string('b',40),"https://nyaa.si/download/1.torrent","",11,200,390L<<20,332);
                var both=new ReleaseCache((_,q)=>Task.FromResult(new SearchResult([q==title?bare:dual],"")),()=>0);
                var all=await both.Find(index,title,10,default);
                var rates=new DirectSpeeds("cold-alias.json");
                Check(all.Rows.Count==2&&rates.Pick(all.Rows,3)==dual&&rates.Pick([bare,dual with{Seeders=0}],3)==bare,
                    "complete magnet-only index still finds seeded simplified bilingual torrent");
            }
        }
    }
    static async Task RunAliasCases(){
        await RunShortTitleCases();
        await RunTranslatedAliasCases();
        await ForeignCases();
        await SourceCases();
        const string cn="月光旅人",jp="月の旅人";
        var verified=new BangumiSubject{VerifiedAnime=true,Id=42,Name=jp,NameCn=cn};
        var index=new AliasIndex("81",cn,verified);
        Check(index.Alternate(cn)==jp&&new AliasIndex("81",jp,verified).Alternate(jp)==cn,"Bangumi queries work in both directions");
        Check(new AliasIndex("81","月光旅客",verified).Alternate(cn)==null&&
            new AliasIndex("81",cn,new(){Name=jp,NameCn=cn,Id=42}).Alternate(cn)==null,"no unverified or inexact metadata");
        Check(index.MatchesStem("【组】【月の旅人】")&&index.MatchesStem("[组] Moon / 月 の 旅 人")&&
            index.MatchesStem("月光旅人 S01"),"brackets, multilingual segments and optional first season");
        Check(new AliasIndex("80","Moon/Light").MatchesStem("[Team] Moon/Light"),"slash inside an official title");
        Check(!index.MatchesStem("[月光旅人] 其他番")&&!index.MatchesStem("月光旅人外传")&&
            !index.MatchesStem("月光旅人 / 月の旅人 第二季")&&!index.MatchesStem("月光旅人 II")&&
            !index.MatchesStem("月光旅人 Part 2")&&!index.MatchesStem("新月光旅人")&&
            !index.MatchesStem("月光旅人 / Moon 2")&&!index.MatchesStem("[剧场版] 月光旅人"),"group, prefix, sequel and season collisions rejected");
        var second=new AliasIndex("82",cn+" 第二季",new(){VerifiedAnime=true,Id=43,Name=jp+" 第2期",NameCn=cn+" 第二季"});
        Check(second.Analyze("[组] 月の旅人 S02E03 [简][1080p]").episode==3&&second.MatchesStem(cn+" 2nd Season")&&
            !second.MatchesStem(cn)&&!second.MatchesStem(jp+" Season 3")&&
            !second.MatchesStem(cn+" 第2期 / "+jp+" S03"),"season must be present and consistent across languages");
        Check(second.Analyze("月の旅人 [03] [S02] [简][1080p]").episode==3&&
            second.Analyze("[组][月光旅人][S02][03][简][1080p]").episode==3&&
            index.Analyze("月の旅人 [03] [S02] [简][1080p]").episode==0&&
            second.Analyze("月光旅人 第 2 季 [03][简][1080p]").episode==3&&
            second.Analyze("月の旅人 Season 2 - 03 [简][1080p]").episode==3&&
            second.Analyze("月の旅人 S02 - 03-06 [简][1080p]").episode==0,"season after episode, spaced season and batch rejection");
        var longTitle=new AliasIndex("83","这是一个非常漫长的旅途");
        Check(longTitle.MatchesStem("这是一个非常漫長的旅途")&&!longTitle.MatchesStem("这是一个非常漫長的旅程")&&
            !longTitle.MatchesStem("这是一个非常漫长的旅途2")&&!index.MatchesStem("月光旅客"),"one internal typo only on long titles");
        string good="[组] 月の旅人 [03][1080p][简日]",wrong="[组] 月光旅人 S02E03 [1080p][简日]";
        string hash=new('a',40);
        string Nyaa(string name)=>$"<item><title>{name}</title><link>https://nyaa.si/download/3.torrent</link><infoHash>{hash}</infoHash></item>";
        string Dmhy(string name)=>$"""<tr><td class="title"><a href="/topics/view/3">{name}</a></td><td><a href="magnet:?xt=urn:btih:{hash}"></a></td></tr>""";
        var garden=JsonSerializer.SerializeToUtf8Bytes(new{resources=new[]{good,wrong}.Select(title=>new{title,type="动画",size=1234,magnet="magnet:?xt=urn:btih:"+hash})});
        Check(Desk.ParseGarden(index,garden).Single().Title==good&&
            Desk.ParseNyaa(index,Encoding.UTF8.GetBytes("<rss>"+Nyaa(wrong)+Nyaa(good)+"</rss>")).Single().Title==good&&
            Desk.ParseDmhy(index,Dmhy(wrong)+Dmhy(good)).Single().Title==good,"three source parsers accept verified Japanese title and reject wrong season");
        foreach(string link in new[]{"https://nyaa.si/download/3.torrent?redirect=other","https://user@nyaa.si/download/3.torrent",
            "https://nyaa.si/download/3.torrent#fragment","https://nyaa.si/download/other","https://nyaa.si.example/download/3.torrent"}){
            var item=Nyaa(good).Replace("https://nyaa.si/download/3.torrent",link);
            Check(Desk.ParseNyaa(index,Encoding.UTF8.GetBytes("<rss>"+item+"</rss>")).Count==0,"only canonical NYAA downloads "+link);
        }
        string injected=Dmhy(good).Replace(hash,hash+"&amp;ws=https://example.invalid/seed&amp;tr=https://example.invalid/track");
        var safe=Desk.ParseDmhy(index,injected).Single();
        Check(safe.Magnet=="magnet:?xt=urn:btih:"+hash&&!Desk.CatalogMagnet(safe).Contains("example.invalid"),"public DMHY strips external URLs");
        var manual=safe with{Source="手动",Magnet=safe.Magnet+"&dn=my-file"};
        Check(Desk.CatalogMagnet(manual)==manual.Magnet,"manual magnet is not rewritten");
        Check(index.Analyze(good.Replace("1080","2160")).episode==0&&index.Analyze(good.Replace("简日","ENG")).episode==0,
            "aliases retain resolution and subtitle requirements");

        const string path="aliases-test.json",opt="moegirl-test.json";
        int reads=0;
        Task<BangumiSubject?> Lookup(string title,DateTime since){reads++;return Task.FromResult<BangumiSubject?>(verified);}
        Task<AliasIndex> Load()=>new AliasCache(path,opt).Resolve("81",cn,default,Lookup);
        void Write(string file,AliasRecord record)=>File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string,AliasRecord>{{"81",record}}));
        File.WriteAllText(path,"{");
        Check((await Load()).Alternate(cn)==jp&&(await Load()).Version==index.Version&&reads==1,"broken cache recovers and verified aliases persist");
        var row=new AliasRecord("81",cn,42,jp,cn,["Moon Traveler"],"Moegirl",DateTime.UtcNow.AddDays(1));
        Write(opt,row);
        var enriched=await Load();
        Check(enriched.Version!=index.Version&&enriched.MatchesStem("Moon Traveler")&&enriched.Alternate(cn)==jp,
            "optional local Moegirl aliases require verified record and keep Bangumi priority");
        Check(!enriched.MatchesStem("Moon Trxveler")&&
            new AliasIndex("81",cn,new(){VerifiedAnime=true,Id=42,NameCn=cn},["Moon Traveler"]).Alternate(cn)==null,
            "optional names are exact-only and never sent as queries");
        foreach(var bad in new[]{row with{Id="82"},row with{BangumiId=43},row with{ExpiresUtc=DateTime.UtcNow.AddDays(-1)},row with{Title="其他"}}){
            Write(opt,bad);
            Check((await Load()).Version==index.Version,"ignore stale or mismatched optional record");
        }
        File.WriteAllText(opt,"bad json");
        Write(path,row with{Source="Bangumi",ExpiresUtc=DateTime.UtcNow.AddMinutes(-1)});
        Check((await Load()).Version==index.Version&&reads==2,"expiry refreshes metadata even with corrupt optional cache");
        var retry=new AliasCache(path,opt);
        var offline=await retry.Resolve("81","其他标题",default,(_,_)=>throw new HttpRequestException());
        Check(offline.MatchesStem("其他标题")&&offline.Alternate("其他标题")==null,"metadata failure retains only original title on ID collision");
        await retry.Resolve("81","其他标题",default,Lookup);
        Check(reads==2,"metadata miss does not repeatedly query Bangumi during plan construction");

        long now=0;
        List<string> calls=[];
        DirectRelease Episode(int n)=>new("NYAA",good,n.ToString("x40"),"","",n,300,100);
        var cache=new ReleaseCache((_,q)=>{
            calls.Add(q);
            SearchResult result=q switch{
                cn=>new([Episode(1),Episode(3)],""),
                jp=>new([Episode(2),Episode(3)],""),
                "error"=>new([],"error"),
                _=>new([],"")
            };
            return Task.FromResult(result);
        },()=>now);
        var filled=await cache.Find(index,cn,0,default);
        Check(filled.Rows.Count==3&&filled.Rows.Any(r=>r.Episode==2)&&calls.SequenceEqual([cn,jp]),"one alternate fills gap and merges duplicate hashes");
        var pendingSource=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var latest=new ReleaseCache((_,q)=>Task.FromResult(new SearchResult([Episode(q==cn?12:13)],"")),()=>0);
        using(var deadline=new CancellationTokenSource(500)){
            var fresh=await latest.Find(index,cn,12,deadline.Token,supplement:pendingSource.Task);
            Check(fresh.Rows.Any(x=>x.Episode==13)&&fresh.Error==""&&!deadline.IsCancellationRequested,
                "stale primary and pending supplement do not starve verified alternate");
        }
        pendingSource.SetResult(new([],""));
        const string raceCn="我的青春恋爱物语果然有问题",raceJp="やはり俺の青春ラブコメはまちがっている";
        var raceSubject=new BangumiSubject{VerifiedAnime=true,Id=84,Name=raceJp,NameCn=raceCn,MatchedAlias=raceJp};
        var raceIndex=new AliasIndex("84",raceJp,raceSubject);
        var officialQuery=Desk.DirectQuery(raceCn);
        var primaryGate=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var raceCalls=new List<string>();
        var raceCache=new ReleaseCache((_,q)=>{
            raceCalls.Add(q);
            return q==raceJp?primaryGate.Task:Task.FromResult(new SearchResult([Episode(13)],""));
        },()=>0);
        var pendingFind=raceCache.Find(raceIndex,raceJp,12,default);
        await Task.Delay(25);
        Check(!pendingFind.IsCompleted&&raceCalls.Contains(raceJp)&&raceCalls.Contains(officialQuery),
            "pending primary lets the verified official Chinese query start concurrently");
        primaryGate.SetResult(new SearchResult([Episode(12)],""));
        var raceResult=await pendingFind.WaitAsync(TimeSpan.FromSeconds(2));
        Check(raceResult.Rows.Select(r=>r.Episode).OrderBy(x=>x).SequenceEqual([12,13])&&raceResult.Error=="",
            "late primary still merges with the earlier official result without hanging");
        var cancelGate=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelCache=new ReleaseCache((_,q)=>q==raceJp?cancelGate.Task:
            Task.FromResult(new SearchResult([Episode(14)],"")),()=>0);
        using var cancelBudget=new CancellationTokenSource();
        var cancelFind=cancelCache.Find(raceIndex,raceJp,12,cancelBudget.Token);
        await Task.Delay(25);
        cancelBudget.Cancel();
        var partial=await cancelFind.WaitAsync(TimeSpan.FromSeconds(2));
        Check(partial.Rows.Any(r=>r.Episode==14)&&partial.Error.Contains("补搜超时"),
            "cancelled pending primary returns the official partial result with a timeout marker");
        cancelGate.TrySetResult(new([],""));
        var supplementGate=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var supplementCache=new ReleaseCache((_,q)=>q==raceJp?supplementGate.Task:
            Task.FromResult(new SearchResult([],"")),()=>0);
        using var supplementBudget=new CancellationTokenSource();
        var supplementFind=supplementCache.Find(raceIndex,raceJp,12,supplementBudget.Token,
            supplement:Task.FromResult(new SearchResult([Episode(15)],"")));
        await Task.Delay(25);
        supplementBudget.Cancel();
        var supplementPartial=await supplementFind.WaitAsync(TimeSpan.FromSeconds(2));
        Check(supplementPartial.Rows.Any(r=>r.Episode==15)&&supplementPartial.Error.Contains("补搜超时"),
            "supplement result survives a cancelled pending primary");
        supplementGate.TrySetResult(new([],""));
        var blankGate=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blankCache=new ReleaseCache((_,_)=>blankGate.Task,()=>0);
        var blankIndex=new AliasIndex("85","空白测试标题");
        using var blankBudget=new CancellationTokenSource();
        var blankFind=blankCache.Find(blankIndex,"空白测试标题",0,blankBudget.Token);
        await Task.Delay(25);
        blankBudget.Cancel();
        bool blankCancelled=false;
        try{await blankFind.WaitAsync(TimeSpan.FromSeconds(2));}catch(OperationCanceledException){blankCancelled=true;}
        Check(blankCancelled,"cancelling a pending primary without partial rows propagates cancellation");
        blankGate.TrySetResult(new([],""));
        now=59999;await cache.Find(index,cn,0,default);
        Check(calls.Count==2,"positive cache hit through 59999ms");
        now++;await cache.Find(index,cn,2,default);
        Check(calls.Count==3&&calls.Last()==cn,"60s expiry and no backfill below automatic baseline");
        calls.Clear();
        await cache.Find(index,"empty",0,default);
        now+=14999;await cache.Get(index,"empty",default);
        Check(calls.SequenceEqual(["empty",jp]),"empty primary falls back once and is cached for 15s");
        now++;await cache.Get(index,"empty",default);
        await cache.Get(index,"error",default);await cache.Get(index,"error",default);
        Check(calls.Count==5,"empty expires at 15s and failed searches retry immediately");
        await cache.Get(enriched,cn,default);await cache.Get(new AliasIndex("99",cn,verified),cn,default);
        Check(calls.Count==7,"cache partitions by ID, alias version and query");
        var completion=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        int started=0;
        var shared=new ReleaseCache((_,_)=>{started++;return completion.Task;},()=>now);
        using var stop=new CancellationTokenSource();
        var one=shared.Get(index,cn,stop.Token);
        var two=shared.Get(index,cn,default);
        stop.Cancel();
        completion.SetResult(filled);
        Check(one.IsCanceled&&await two==filled&&started==1,"shared request survives one cancelled waiter");
    }
}
