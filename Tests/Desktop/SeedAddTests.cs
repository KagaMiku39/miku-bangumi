using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

sealed class SeedAddQb:HttpMessageHandler {
    internal sealed class FileRow {
        internal int Index;
        internal string Name="";
        internal int Priority=1;
    }
    internal readonly List<Transfer> Tasks=[];
    internal readonly List<string> AddHashes=[];
    internal List<FileRow>? Files;
    internal string? SeedAddHash;
    internal string? SeedAddFolder;
    internal bool AcceptThenTimeout;
    internal int DropBeforeAccept;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path is "/app/version" or "/auth/login")return new(){Content=new StringContent("Ok.")};
        if(path=="/transfer/info")return new(){Content=new StringContent("""{"dl_rate_limit":0,"connection_status":"connected"}""",Encoding.UTF8,"application/json")};
        if(path=="/torrents/info")return new(){Content=new StringContent(JsonSerializer.Serialize(Tasks),Encoding.UTF8,"application/json")};
        if(path=="/torrents/files"){
            var rows=(Files??[]).Select(f=>new{index=f.Index,name=f.Name,priority=f.Priority});
            return new(){Content=new StringContent(JsonSerializer.Serialize(rows),Encoding.UTF8,"application/json")};
        }
        if(path=="/torrents/filePrio"){
            string body=await request.Content!.ReadAsStringAsync(token);
            var form=body.Split('&').Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>System.Net.WebUtility.UrlDecode(p[1]));
            var ids=form["id"].Split('|').Select(int.Parse).ToHashSet();
            int priority=int.Parse(form["priority"]);
            foreach(var row in Files??[])if(ids.Contains(row.Index))row.Priority=priority;
            return new(){Content=new StringContent("Ok.")};
        }
        if(path is "/torrents/start" or "/torrents/stop"){
            string body=await request.Content!.ReadAsStringAsync(token);
            var hashes=System.Net.WebUtility.UrlDecode(body).Split('=').Last().Split('|');
            for(int i=0;i<Tasks.Count;i++)if(hashes.Contains(Tasks[i].hash))
                Tasks[i]=Tasks[i] with{state=path=="/torrents/start"?"downloading":"stoppedDL"};
            return new();
        }
        if(path=="/torrents/add"){
            bool multipart=request.Content?.Headers.ContentType?.MediaType?.StartsWith("multipart/",StringComparison.OrdinalIgnoreCase)==true;
            if(!multipart)throw new InvalidOperationException("seed test expects multipart torrent add");
            await request.Content!.ReadAsByteArrayAsync(token);
            string hash=SeedAddHash??throw new InvalidOperationException("SeedAddHash not configured");
            string folder=SeedAddFolder??throw new InvalidOperationException("SeedAddFolder not configured");
            AddHashes.Add(hash);
            if(DropBeforeAccept>0){DropBeforeAccept--;throw new HttpRequestException("connection dropped before qB accepted seed");}
            if(Tasks.All(t=>!t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase))){
                bool selection=Files!=null;
                Tasks.Add(new Transfer(hash,"测试",selection?"stoppedDL":"downloading",0,0,"",folder,300));
            }
            if(AcceptThenTimeout){AcceptThenTimeout=false;throw new TaskCanceledException("response timed out after qB accepted seed");}
            return new(){Content=new StringContent("Ok.")};
        }
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

partial class Desk {
    internal void ExerciseSeedBackedRecovery(SeedAddQb qb)=>Task.Run(async()=>{
        static string B(string value)=>Encoding.UTF8.GetByteCount(value)+":"+value;
        static (byte[] Data,string Hash,string[] Files) Seed(string fileName,bool withFonts){
            string info;
            if(withFonts){
                var sb=new StringBuilder("d5:filesl");
                sb.Append("d6:lengthi100e4:pathl").Append(B(fileName)).Append("ee");
                sb.Append("d6:lengthi20e4:pathl").Append(B("x[Fonts].zip")).Append("ee");
                sb.Append("e4:name4:show12:piece lengthi100e6:pieces40:").Append('1',40).Append('e');
                info=sb.ToString();
            }else{
                info="d6:lengthi100e4:name"+B(fileName)+"12:piece lengthi100e6:pieces20:12345678901234567890e";
            }
            string hash=Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(info)));
            byte[] data=Encoding.ASCII.GetBytes("d4:info"+info+"e");
            TorrentGuard.Inspect(data,hash,test:true,selective:true);
            return (data,hash,TorrentGuard.Inspect(data,hash,selective:true).Files);
        }
        void Reset(string id,string title){
            DirectStore.All.Clear();state.Jobs.Clear();state.Blocked.Clear();state.DirectAddIntents.Clear();state.Groups.Clear();
            state.DownloadsPaused=false;DirectPlanStore.Data.Active=false;prefs.Resume.Clear();prefs.LatestOnly.Clear();
            DirectStore.All[id]=new DirectSubscription{Id=id,Title=title,Baseline=1};
        }
            // NYAA seed Add path: qB accepts the multipart POST, response is lost.
            string id="820000201",title="种子单文件已接受";
            var seed=Seed("a.mkv",false);
            Reset(id,title);
            string folder=Path.Combine(Host.Root,Feed.FolderName(title));
            var release=new DirectRelease("NYAA",title+" 第2集",seed.Hash,"https://example.invalid/a.torrent","",2,350,seed.Data.Length,40);
            string key=id+"-2";
            var intent=new DirectAddIntent(key,id,title,release,folder,JobOrigin.AutoFollow,false,false,false,true,false);
            state.DirectAddIntents[key]=intent;state.Save();
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.Files=null;qb.SeedAddHash=seed.Hash;qb.SeedAddFolder=folder;
            qb.AcceptThenTimeout=true;qb.DropBeforeAccept=0;
            bool timedOut=false;
            try{await SendDirectAdd(intent,seed.Data,false);}catch(TaskCanceledException){timedOut=true;}
            DesktopTests.Check(timedOut&&!state.Jobs.ContainsKey(key)&&state.DirectAddIntents.ContainsKey(key)&&
                qb.AddHashes.Count==1&&qb.Tasks.Count==1&&File.Exists(Downloader.Cache(seed.Hash)),
                "seed Add accepted-timeout keeps intent and cached torrent without a Job");
            bool recovered=await ReconcileDirectAdd(DirectStore.All[id],intent,()=>false);
            DesktopTests.Check(recovered&&state.Jobs.TryGetValue(key,out var job)&&job.Hash==seed.Hash&&
                state.DirectAddIntents.Count==0&&qb.AddHashes.Count==1&&qb.Tasks.Count==1,
                "seed Add accepted-timeout reconciles the existing task without replaying POST");

            // NYAA seed Add path: connection drops before qB accepts, then retries the same cached hash.
            string id2="820000202",title2="种子单文件未接受";
            var seed2=Seed("b.mkv",false);
            Reset(id2,title2);
            string folder2=Path.Combine(Host.Root,Feed.FolderName(title2));
            var release2=new DirectRelease("NYAA",title2+" 第2集",seed2.Hash,"https://example.invalid/b.torrent","",2,350,seed2.Data.Length,40);
            string key2=id2+"-2";
            var intent2=new DirectAddIntent(key2,id2,title2,release2,folder2,JobOrigin.AutoFollow,false,false,false,true,false);
            state.DirectAddIntents[key2]=intent2;state.Save();
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.Files=null;qb.SeedAddHash=seed2.Hash;qb.SeedAddFolder=folder2;
            qb.AcceptThenTimeout=false;qb.DropBeforeAccept=1;
            bool dropped=false;
            try{await SendDirectAdd(intent2,seed2.Data,false);}catch(HttpRequestException){dropped=true;}
            DesktopTests.Check(dropped&&!state.Jobs.ContainsKey(key2)&&state.DirectAddIntents.ContainsKey(key2)&&
                qb.AddHashes.SequenceEqual([seed2.Hash])&&qb.Tasks.Count==0&&File.Exists(Downloader.Cache(seed2.Hash)),
                "unaccepted seed Add keeps only its persisted intent and cached torrent");
            bool recovered2=await ReconcileDirectAdd(DirectStore.All[id2],intent2,()=>false);
            DesktopTests.Check(recovered2&&state.Jobs.TryGetValue(key2,out var job2)&&job2.Hash==seed2.Hash&&
                state.DirectAddIntents.Count==0&&qb.AddHashes.SequenceEqual([seed2.Hash,seed2.Hash])&&qb.Tasks.Count==1,
                "unaccepted seed Add retries only the cached original hash and commits after acceptance");

            // NYAA selection/collection path: qB accepts selection add then response times out.
            string id3="820000203",title3="种子选集已接受";
            var seed3=Seed("v.mkv",true);
            Reset(id3,title3);
            string folder3=Path.Combine(Host.Root,Feed.FolderName(title3));
            var release3=new DirectRelease("NYAA",title3+" 第2集",seed3.Hash,"https://example.invalid/c.torrent","",2,350,seed3.Data.Length,40);
            string key3=id3+"-2";
            var intent3=new DirectAddIntent(key3,id3,title3,release3,folder3,JobOrigin.AutoFollow,false,false,false,true,true);
            state.DirectAddIntents[key3]=intent3;state.Save();
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.Files=seed3.Files.Select((n,i)=>new SeedAddQb.FileRow{Index=i,Name=n,Priority=1}).ToList();
            qb.SeedAddHash=seed3.Hash;qb.SeedAddFolder=folder3;qb.AcceptThenTimeout=true;qb.DropBeforeAccept=0;
            bool selectionTimedOut=false;
            try{await SendDirectAdd(intent3,seed3.Data,false);}catch(TaskCanceledException){selectionTimedOut=true;}
            DesktopTests.Check(selectionTimedOut&&state.DirectAddIntents.ContainsKey(key3)&&!state.Jobs.ContainsKey(key3)&&
                qb.Tasks.Count==1&&qb.AddHashes.Count==1&&File.Exists(Downloader.Cache(seed3.Hash)),
                "seed selection accepted-timeout keeps its intent and qB task without fake success");
            bool recovered3=await ReconcileDirectAdd(DirectStore.All[id3],intent3,()=>false);
            DesktopTests.Check(recovered3&&state.Jobs.TryGetValue(key3,out var job3)&&job3.Hash==seed3.Hash&&
                state.DirectAddIntents.Count==0&&qb.AddHashes.Count==1&&qb.Tasks.Count==1,
                "seed selection accepted-timeout reconciles the accepted hash without a second POST");

            // NYAA selection/collection path: qB did not accept; retry must keep the selection and same hash.
            string id4="820000204",title4="种子选集未接受";
            var seed4=Seed("w.mkv",true);
            Reset(id4,title4);
            string folder4=Path.Combine(Host.Root,Feed.FolderName(title4));
            var release4=new DirectRelease("NYAA",title4+" 第2集",seed4.Hash,"https://example.invalid/d.torrent","",2,350,seed4.Data.Length,40);
            string key4=id4+"-2";
            var intent4=new DirectAddIntent(key4,id4,title4,release4,folder4,JobOrigin.AutoFollow,false,false,false,true,true);
            state.DirectAddIntents[key4]=intent4;state.Save();
            qb.Tasks.Clear();qb.AddHashes.Clear();qb.Files=seed4.Files.Select((n,i)=>new SeedAddQb.FileRow{Index=i,Name=n,Priority=1}).ToList();
            qb.SeedAddHash=seed4.Hash;qb.SeedAddFolder=folder4;qb.AcceptThenTimeout=false;qb.DropBeforeAccept=1;
            bool selectionDropped=false;
            try{await SendDirectAdd(intent4,seed4.Data,false);}catch(HttpRequestException){selectionDropped=true;}
            DesktopTests.Check(selectionDropped&&state.DirectAddIntents.ContainsKey(key4)&&!state.Jobs.ContainsKey(key4)&&
                qb.AddHashes.SequenceEqual([seed4.Hash])&&qb.Tasks.Count==0&&File.Exists(Downloader.Cache(seed4.Hash)),
                "unaccepted selection keeps its intent and cached torrent");
            bool recovered4=await ReconcileDirectAdd(DirectStore.All[id4],intent4,()=>false);
            DesktopTests.Check(recovered4&&state.Jobs.TryGetValue(key4,out var job4)&&job4.Hash==seed4.Hash&&
                state.DirectAddIntents.Count==0&&qb.AddHashes.SequenceEqual([seed4.Hash,seed4.Hash])&&
                qb.Tasks.Count==1&&qb.Tasks[0].state=="downloading",
                "unaccepted selection retries with the cached torrent, applies selection and starts after acceptance");
        }).GetAwaiter().GetResult();
}
