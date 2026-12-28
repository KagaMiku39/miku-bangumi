using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

sealed class DirectAddQb:HttpMessageHandler {
        internal readonly List<Transfer> Tasks=[];
        internal readonly List<string> AddHashes=[];
        internal bool AcceptThenTimeout;
        internal int DropBeforeAccept;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            string path=request.RequestUri!.AbsolutePath;
            if(path is "/app/version" or "/auth/login")return new(){Content=new StringContent("Ok.")};
            if(path=="/transfer/info")return new(){Content=new StringContent("""{"dl_rate_limit":0,"connection_status":"connected"}""",Encoding.UTF8,"application/json")};
            if(path=="/torrents/info")return new(){Content=new StringContent(JsonSerializer.Serialize(Tasks),Encoding.UTF8,"application/json")};
            if(path=="/torrents/add"){
                string body=await request.Content!.ReadAsStringAsync(token);
                var form=body.Split('&').Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>System.Net.WebUtility.UrlDecode(p[1]));
                string hash=form["urls"].Split(':').Last();
                AddHashes.Add(hash);
                if(DropBeforeAccept>0){
                    DropBeforeAccept--;
                    throw new HttpRequestException("connection dropped before qB accepted");
                }
                if(Tasks.All(t=>!t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase)))
                    Tasks.Add(new Transfer(hash,"测试",form["stopped"]=="true"?"stoppedDL":"downloading",0,0,"",form["savepath"],300));
                if(AcceptThenTimeout){
                    AcceptThenTimeout=false;
                    throw new TaskCanceledException("response timed out after qB accepted the add");
                }
                return new(){Content=new StringContent("Ok.")};
            }
            if(path is "/torrents/topPrio" or "/torrents/start" or "/torrents/stop" or "/torrents/delete")return new();
            throw new InvalidOperationException("unexpected fake qB request "+path);
        }
}

partial class Desk {
    internal void ExerciseDirectAddRecovery(DirectAddQb qb){
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>5000)throw new TimeoutException();}while(directWorking||working);
        }
        void Sync(){var task=SyncDirect();Pump();task.GetAwaiter().GetResult();}
        DirectRelease Release(string title,string hash,int episode)=>new("测试",title,hash,"","magnet:?xt=urn:btih:"+hash,episode,350,400000000,40);
        ShowInTaskbar=false;Opacity=0;Show();
        try{
            // Branch 1: qB accepted H1, then the HTTP response was lost.
            string id="820000101",title="模糊添加已接受";
            string h1=new('c',40),h2=new('d',40);
            var first=Release(title+" 第2集 H1",h1,2);
            var second=Release(title+" 第2集 H2",h2,2);
            List<DirectRelease> rows=[first];
            DirectStore.All.Clear();state.Jobs.Clear();state.Blocked.Clear();state.DownloadsPaused=false;
            DirectPlanStore.Data.Active=false;prefs.Resume.Clear();
            var sub=new DirectSubscription{Id=id,Title=title,Baseline=1};
            DirectStore.All[id]=sub;
            LookupEpisodes=(_,_,_)=>Task.FromResult(new SearchResult(rows.ToList(),""));
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.AcceptThenTimeout=true;qb.DropBeforeAccept=0;
            initialFollowCheck=true;
            Sync();
            string key=id+"-2";
            DesktopTests.Check(!state.Jobs.ContainsKey(key)&&qb.AddHashes.SequenceEqual([h1])&&
                state.DirectAddIntents.ContainsKey(key)&&State.Read().DirectAddIntents.ContainsKey(key),
                "accepted timeout persists H1 intent without pretending it is a job");
            rows=[second];
            sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
            Sync();
            DesktopTests.Check(state.Jobs.TryGetValue(key,out var job)&&job.Hash==h1&&qb.AddHashes.SequenceEqual([h1])&&
                qb.Tasks.Count==1&&qb.Tasks[0].hash==h1&&state.DirectAddIntents.Count==0&&
                State.Read().DirectAddIntents.Count==0,
                "accepted timeout reconciles H1 even when H2 becomes the preferred candidate");
            for(int i=0;i<2;i++){
                sub.LastAttemptUtc=DateTime.MinValue;
                Sync();
            }
            DesktopTests.Check(qb.AddHashes.Count==1&&state.Jobs[key].Hash==h1&&qb.Tasks.Count==1,
                "reconciled direct add is not posted again on later syncs");

            // Branch 2: qB did not accept H3 (the connection dropped before acceptance).
            string id2="820000102",title2="模糊添加未接受";
            string h3=new('e',40),h4=new('f',40);
            var first2=Release(title2+" 第2集 H3",h3,2);
            var second2=Release(title2+" 第2集 H4",h4,2);
            rows=[first2];
            DirectStore.All.Clear();state.Jobs.Clear();state.Blocked.Clear();state.DirectAddIntents.Clear();
            state.DownloadsPaused=false;DirectPlanStore.Data.Active=false;prefs.Resume.Clear();
            var sub2=new DirectSubscription{Id=id2,Title=title2,Baseline=1};
            DirectStore.All[id2]=sub2;
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.AcceptThenTimeout=false;qb.DropBeforeAccept=1;
            initialFollowCheck=true;
            Sync();
            string key2=id2+"-2";
            DesktopTests.Check(!state.Jobs.ContainsKey(key2)&&qb.AddHashes.SequenceEqual([h3])&&
                state.DirectAddIntents.ContainsKey(key2)&&State.Read().DirectAddIntents.ContainsKey(key2),
                "unaccepted add is not recorded as a job and keeps the same pending hash");
            rows=[second2];
            sub2.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
            Sync();
            DesktopTests.Check(state.Jobs.TryGetValue(key2,out var job2)&&job2.Hash==h3&&
                qb.AddHashes.SequenceEqual([h3,h3])&&qb.Tasks.Count==1&&qb.Tasks[0].hash==h3&&state.DirectAddIntents.Count==0,
                "unaccepted add retries only its original hash and records it after acceptance");
            for(int i=0;i<2;i++){
                sub2.LastAttemptUtc=DateTime.MinValue;
                Sync();
            }
            DesktopTests.Check(qb.AddHashes.Count==2&&state.Jobs[key2].Hash==h3&&qb.Tasks.Count==1&&
                !qb.AddHashes.Contains(h4),"retried direct add is stable after confirmation");
        }finally{Hide();}
    }
}
