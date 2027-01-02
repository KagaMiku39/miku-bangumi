using System.Diagnostics;

partial class Desk {
    internal void CheckSyncLatency(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        var clock=Stopwatch.StartNew();
        using var d=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        d.ShowInTaskbar=false;d.Opacity=0;d.Show();Application.DoEvents();
        Console.WriteLine($"show={clock.ElapsedMilliseconds} dpi={d.DeviceDpi}");
        var previous=SynchronizationContext.Current;
        using var ui=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        try{
            d.P54PumpTask(CheckWindow(),"bounded window");
            d.P54ResetDesk(qb);
            var sample=new DirectSubscription{Id="854061004",Title="切换暂停",Baseline=5};
            DirectStore.All[sample.Id]=sample;
            var gate=new TaskCompletionSource<SearchResult>();
            d.LookupEpisodes=(_,_,_)=>gate.Task;
            var pending=d.DownloadDirectAvailable([sample.Id],false,skipRemoved:true);
            P54Require(!pending.IsCompleted,"waiting for search");
            d.pauseRevision+=2;
            d.status.Text="已恢复";
            gate.SetResult(new([],""));
            d.P54PumpTask(pending,"pause and resume");
            P54Require(d.status.Text=="已恢复"&&qb.AddAttempts.Count==0,"cancelled search cannot overwrite newer feedback");
            var later=new DirectSubscription{Id="854061005",Title="第二部",Baseline=5};
            DirectStore.All[later.Id]=later;
            var hash=P54Hash("pause-first");
            sample.RestoreEpisodes[6]=hash;
            DirectStore.Save();
            var late=new TaskCompletionSource<SearchResult>();
            d.LookupEpisodes=(sub,_,_)=>sub==later?late.Task:Task.FromResult(new SearchResult(
                [P54Row("切换暂停 第06集 [1080p][简体]",hash,"动漫花园",6,300,350L<<20,40)],""));
            var batch=d.DownloadDirectAvailable([sample.Id,later.Id],false,skipRemoved:true);
            async Task Interrupt(){
                while(!batch.IsCompleted&&!d.status.Text.Contains("2/2"))await Task.Delay(10);
                P54Require(!batch.IsCompleted&&qb.AddAccepted.SequenceEqual([hash]),"first add before interruption");
                d.pauseRevision+=2;
                d.status.Text="已恢复";
                late.SetResult(new([],""));
                await batch;
            }
            d.P54PumpTask(Interrupt(),"pause after first add");
            P54Require(State.Read().Jobs[sample.Id+"-6"].Hash==hash,"accepted job on disk");
            var saved=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,DirectSubscription>>(
                File.ReadAllBytes("direct-subs.json"))!;
            P54Require(!saved[sample.Id].RestoreEpisodes.ContainsKey(6)&&d.status.Text=="已恢复"&&
                qb.AddAttempts.Count==1,"accepted subscription on disk without stale feedback");
            foreach(bool manual in new[]{false,true})
            foreach(int count in new[]{1,3,6,6,6,30}){
                d.P54ResetDesk(qb);
                var ids=Enumerable.Range(0,count).Select(i=>(854061000+i).ToString()).ToArray();
                var now=DateTime.UtcNow;
                for(int i=0;i<count;i++)DirectStore.All[ids[i]]=new DirectSubscription{
                    Id=ids[i],Title="样本"+i,Baseline=5,FollowedUtc=now.AddMinutes(-i)};
                var counter=new object();
                int active=0,peak=0,calls=0;
                long first=-1,fourth=-1,ready=-1,last=0,gap=0;
                using var timer=new System.Windows.Forms.Timer{Interval=15};
                timer.Tick+=(_,_)=>{
                    long ms=clock.ElapsedMilliseconds;
                    gap=Math.Max(gap,ms-last);last=ms;
                    if(first<0&&qb.AddAccepted.Count>0)first=ms;
                };
                d.LookupEpisodes=async (s,after,backfill)=>{
                    int i=Array.IndexOf(ids,s.Id);
                    if(i==3)fourth=clock.ElapsedMilliseconds;
                    lock(counter){calls++;peak=Math.Max(peak,++active);}
                    await Task.Delay(i is 0 or 3?300:25);
                    lock(counter)active--;
                    if(i!=3)return new([],i==1?"timeout":"");
                    ready=clock.ElapsedMilliseconds;
                    return new([P54Row("样本3 第06集 [1080p][简体]",P54Hash("061"),"动漫花园",6,300,350L<<20,40)],"");
                };
                async Task Manual(){
                    int n=0;
                    await foreach(var (sub,result) in d.SearchManual(ids,null,false,true,null)){
                        P54Require(sub.Id==ids[n++],"manual order");
                        if(result.Rows.Count>0)first=clock.ElapsedMilliseconds;
                    }
                    P54Require(n==count,"manual complete");
                }
                clock.Restart();timer.Start();
                d.P54PumpTask(manual?Manual():d.SyncDirect(),"061");
                timer.Stop();
                long end=clock.ElapsedMilliseconds;
                if(first<0&&qb.AddAccepted.Count>0)first=end;
                Console.WriteLine($"manual={manual} n={count} calls={calls} peak={peak} fourth={fourth} ready={ready} first={first} end={end} gap={Math.Max(gap,end-last)}");
                if(!manual){
                    var attempts=ids.Select(id=>DirectStore.All[id].LastAttemptUtc).ToArray();
                    P54Require(attempts.All(t=>t>=now)&&attempts.SequenceEqual(attempts.Order()),
                        "automatic delivery visits every subscription in order");
                }
                P54Require(calls==count&&peak<=3&&active==0&&(count<4||first>=0),"bounded complete reads");
            }
        }finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }

    static async Task CheckWindow(){
        var items=Enumerable.Range(0,10).Select(i=>new DirectSubscription{Id=i.ToString(),Baseline=1}).ToArray();
        var gates=items.Select(_=>new TaskCompletionSource<SearchResult>()).ToArray();
        int started=0,received=0;
        bool stopped=false;
        Task<SearchResult> Read(DirectSubscription item){
            P54Require(items[started]==item,"ordered launch");
            return gates[started++].Task;
        }
        async Task Run(){
            await foreach(var (item,result) in OrderedReads(items,Read,()=>stopped,true)){
                P54Require(item==items[received++]&&result!=null,"ordered delivery");
            }
        }
        var run=Run();
        P54Require(started==3,"initial concurrency");
        for(int i=1;i<=5;i++){
            gates[i].SetResult(new([],""));
            await Task.Yield();
            P54Require(started==Math.Min(6,i+3)&&received==0,"refill behind slow head with bounded buffer");
        }
        stopped=true;
        gates[0].SetResult(new([],""));
        await run;
        P54Require(started==6&&received==0,"pause rejects late results");
        items[2].Baseline=-1;
        started=received=0;
        await foreach(var (item,result) in OrderedReads(items[..5],ReadConfirmed,()=>false,true)){
            P54Require(item==items[received++]&&(result==null)==(item.Baseline<0),"baseline order");
            if(result==null)P54Require(started==2,"baseline barrier");
        }
        P54Require(started==4&&received==5,"baseline serialized once");
        Task<SearchResult> ReadConfirmed(DirectSubscription item){
            started++;
            return Task.FromResult(new SearchResult([],""));
        }
    }
}
