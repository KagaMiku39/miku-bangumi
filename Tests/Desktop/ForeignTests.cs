using System.Text.Json;
using System.Net.Http;

static partial class DesktopTests {
    static async Task ForeignCases(){
        await SubtitleCases();
        const string raw="[SubsPlease] Sousou no Frieren - 01 (1080p) [ABC].mkv";
        string[] frieren=["Sousou no Frieren"];
        Check(Desk.ForeignEpisode(raw,frieren)==1,"allow exact verified foreign title");
        foreach(var bad in new[]{"S02E01","01-12","01 OVA","01 [2160p]","01 [简中]","01 [Batch]"})
            Check(Desk.ForeignEpisode(raw.Replace("01",bad),frieren)==0,"foreign episode blocked "+bad);
        Check(Desk.ForeignEpisode(raw,["Another Show"])==0,"unrelated foreign title");
        var native=new DirectRelease("NYAA","[Group] 芙莉莲 01","a","","",1,300,400000000,8);
        var ready=native with{Sidecar=true,Title=raw,Hash="b",Seeders=300};
        var history=new DirectSpeeds();
        Check(history.Pick([native,ready],3)==ready,"verified exact subtitle can beat a sparse release");
        Check(history.Pick([native,ready with{CrossVersion=true}],3)==native,"prefer ready Chinese video over uncertain cut");
        Check(history.Pick([native,ready with{Episode=2}],3)==native,"never compare different episodes");
        var risk=ready with{CrossVersion=true,Seeders=500};
        var seeded=ready with{TorrentUrl="https://nyaa.si/download/1.torrent"};
        Check(history.Pick([native with{Seeders=0},seeded],3)==seeded,"live exact sidecar beats zero seed native");
        Check(history.Pick([native,seeded with{CrossVersion=true}],3)==native,"uncertain subtitle must not replace viable native");
        Check(history.Pick([risk,ready with{Seeders=8}],3).CrossVersion==false&&
            history.Pick([risk],3)==risk,"cross-cut fallback only without a ready edition");
        const string cn="某暗部的少女共栖",jp="とある暗部の少女共棲",en="Toaru Anbu no Item";
        var show=new BangumiSubject{Id=537738,Name=jp,NameCn=cn,VerifiedAnime=true};
        var obj=new{id=show.Id,type=2,name=jp,name_cn=cn,platform="TV",
            infobox=new[]{new{key="别名",value=new[]{en,"TOARU ANBU NO ITEM","A Certain Dark Item","Item","Other | show",
                "Other OVA","Other Season 2","Other S02","Other Movie","Other \n Show","https://example.org"}.Select(v=>new{v}).ToArray()}}};
        byte[] data=JsonSerializer.SerializeToUtf8Bytes(obj);
        var names=ForeignReleaseSearch.ReadNames(show,data);
        Check(names.SequenceEqual([en,"A Certain Dark Item"]),"foreign keys bounded, distinct, unrelated formats rejected");
        foreach(var changed in new[]{obj with{id=3},obj with{type=1},obj with{name="wrong"},obj with{name_cn="other"},obj with{platform="剧场版"}})
            Check(ForeignReleaseSearch.ReadNames(show,JsonSerializer.SerializeToUtf8Bytes(changed)).Length==0,"foreign details agree with subject");
        Check(ForeignReleaseSearch.Keyword("Kyouran Reijou Nia Liston: Extra")=="Kyouran Reijou Nia Liston","foreign query preserves whole words");
        var index=new AliasIndex("82",cn,show);
        var expanded=index.WithForeign(names);
        var j=new Job("82-3",cn,3,"[G] Toaru Anbu no Item - 03 (1080p).mkv",new('a',40),"folder",Origin:JobOrigin.AutoFollow,MatchChinese:true);
        var t=new Transfer(j.Hash,"old","stalledDL",0,0,"","folder",1);
        var fallback=native with{Hash=new('b',40),Title=$"[G] {cn} - 03 [简][1080p]",Episode=3};
        DirectRelease? Recover(Job old)=>DirectSwitchPolicy.Choose(old,t,expanded,[fallback],_=>0,_=>false,measuredTrial:true);
        Check(Recover(j)==fallback&&Recover(j with{Title=j.Title.Replace("03","02")})==null&&
            Recover(j with{Title=j.Title.Replace("Item","Itex")})==null,"verified sidecar can recover to same native episode only");
        Check(index.ForeignSubject==show&&index.Version!=expanded.Version&&expanded.MatchesStem(en)&&!index.MatchesStem(en)&&
            !expanded.MatchesStem("Toaru Anbu no Itex")&&!expanded.MatchesStem("Toaru Anbu no Item Season 2"),"exact-only aliases isolated");
        Check(expanded.Analyze($"[A] {en} - 03 [1080p][简中]").episode==3&&
            expanded.Analyze($"[A] {en} - 03 [1080p][MultiSub]").episode==0&&
            expanded.Analyze($"[A] {en} - 03 [2160p][简中]").episode==0,"foreign query retains Chinese and resolution gates");
        var star=new AliasIndex("611077","名侦探 光之美少女",new(){Id=611077,VerifiedAnime=true,
            Name="名探偵プリキュア！",NameCn="名侦探光之美少女！"}).WithForeign(["Star Detective Precure!"]);
        foreach(string lang in new[]{"CHS&JPN","CHT&JPN","CHS/CHT&JPN"}){
            var row=star.Analyze($"[FLsnow][名探偵プリキュア！/Star Detective Precure！][1080p][45][{lang}]");
            Check(row.episode==45&&row.score/100==2,"resolution before episode and bilingual tag "+lang);
        }
        Check(new[]{"[1080p][45][JPN]","[2160p][45][CHS]","[1080p][39-45][CHS]","[S02][1080p][45][CHS]"}
            .All(t=>star.Analyze("[A][Star Detective Precure!]"+t).episode==0),"resolution order does not bypass quality, season, batch or Chinese guards");
        DirectRelease Ep(int ep)=>new("NYAA",cn,ep.ToString("x40"),"","",ep,300,1);
        SearchResult first=new([Ep(1),Ep(3)],"source offline");
        int reads=0,calls=0;
        var feeds=new ReleaseCache((idx,q)=>{
            calls++;
            Check(q==en&&idx.MatchesStem(en),"verified foreign query and exact match");
            return Task.FromResult(new SearchResult([Ep(2),Ep(3)],""));
        },()=>0);
        var service=new ForeignReleaseSearch((_,_)=>{reads++;return Task.FromResult(data);},feeds);
        var result=await service.Supplement(index,cn,first,default);
        await service.Supplement(index,cn,first,default);
        await service.Supplement(new AliasIndex("82",cn),cn,first,default);
        Check(reads==1&&calls==1&&result.Error==first.Error&&result.Rows.Count==3&&!ReleaseCache.HasGaps(result,0),
            "one request cached, preserve results and dedupe hashes");
        List<string> queried=[];
        var backup=new ForeignReleaseSearch((_,_)=>Task.FromResult(data),new ReleaseCache((idx,q)=>{
            queried.Add(q);
            return Task.FromResult(new SearchResult(q==en?[]:[Ep(2)],""));
        },()=>0));
        Check((await backup.Supplement(index,cn,first,default)).Rows.Count==3&&queried.SequenceEqual([en,"A Certain Dark Item"]),
            "second spelling only after the first has no eligible release");
        foreach(var failure in new Exception[]{new HttpRequestException(),new TaskCanceledException(),new JsonException()})
            Check(await new ForeignReleaseSearch((_,_)=>throw failure,feeds).Supplement(index,cn,first,default)==first,
                "optional failure keeps primary results");
        using var stop=new CancellationTokenSource();
        var slow=new ReleaseCache((idx,q)=>{
            if(q==cn)return Task.FromResult(first);
            stop.Cancel();return Task.FromCanceled<SearchResult>(stop.Token);
        },()=>0);
        var partial=await slow.Find(index,cn,0,stop.Token,keepPartial:true);
        Check(partial.Rows==first.Rows&&partial.Error.Contains("超时"),"manual timeout preserves partial releases");
    }
}
