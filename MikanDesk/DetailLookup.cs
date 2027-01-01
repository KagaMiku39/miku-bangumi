partial class Desk {
    async Task<string> LoadCatalogue(DirectSubscription sub,Catalogue catalogue,CancellationToken token){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        string sourceError="",datesError="";
        List<DirectRelease> rows=[];
        var dates=catalogue.Dates;
        async Task Sources(){
            try{
                var result=await (DetailSearch!=null?DetailSearch(sub,timeout.Token):
                    testing?Task.FromResult(new SearchResult([],"")):FetchDirect(sub,timeout.Token,0,true)).WaitAsync(timeout.Token);
                rows=result.Rows;
                sourceError=result.Error;
                if(result.HasBatch&&result.Rows.Count==0&&sourceError=="")sourceError=result.EmptyHint;
            }catch(Exception ex){sourceError=ex is OperationCanceledException?"取源超时":Sync.Explain(ex);}
        }
        async Task Dates(){
            try{
                dates=await (DetailDates!=null?DetailDates(sub.Title,timeout.Token):
                    testing?Task.FromResult(new List<Broadcast>()):BangumiInfo.Broadcasts(sub.Title,timeout.Token)).WaitAsync(timeout.Token);
            }catch(Exception ex){datesError=ex is OperationCanceledException?"资料超时":"剧集资料不可用";}
        }
        await Task.WhenAll(Sources(),Dates());
        token.ThrowIfCancellationRequested();
        catalogue.Rows=rows;catalogue.Dates=dates;
        catalogue.SourceError=sourceError;catalogue.DatesError=datesError;
        return string.Join(" · ",new[]{sourceError,datesError}.Where(x=>x.Length>0));
    }
}
