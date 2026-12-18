using System.Net.Http;
using System.Text;
using System.Text.Json;

static partial class DesktopTests {
    static async Task RunAliasCases(){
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
