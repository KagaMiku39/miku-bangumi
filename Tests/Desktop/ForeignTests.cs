using System.Text.Json;
using System.Net.Http;

static partial class DesktopTests {
    static async Task ForeignCases(){
        await SubtitleCases();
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
