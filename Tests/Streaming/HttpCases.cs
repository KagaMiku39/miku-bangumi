using System.Net;
using System.Net.Http;
using System.Text;
using static StreamingTests;

// HTTP data-plane cases: real sockets against the loopback range server, with
// a mutable fake "piece state" backing. No qB process or real media is used.
static class HttpCases {
    static readonly HttpClient Http=new(new HttpClientHandler{UseProxy=false}){Timeout=TimeSpan.FromSeconds(30)};

    sealed class Backing {
        internal int[] States=[];
        internal string State="downloading";
        internal double Progress;
        internal Task<StreamBacking?> Read(CancellationToken ct)=>Task.FromResult<StreamBacking?>(new StreamBacking((int[])States.Clone(),State,Progress));
    }

    static async Task<byte[]> ReadExact(Stream s,int n){
        var b=new byte[n];int got=0;
        while(got<n){int r=await s.ReadAsync(b.AsMemory(got,n-got));if(r<=0)throw new EndOfStreamException();got+=r;}
        return b;
    }
    static byte[] Slice(byte[] data,int at,int len)=>data.AsSpan(at,len).ToArray();
    static async Task<HttpResponseMessage> Send(string url,HttpMethod method,string? range,CancellationToken ct=default){
        var req=new HttpRequestMessage(method,url);
        if(range!=null)req.Headers.TryAddWithoutValidation("Range",range);
        return await Http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
    }
    static async Task<(StreamSession Session,StreamServer Server,byte[] Data,Backing Backing,string Url)> Setup(Tmp tmp,string name,int pieceSize,int total,params int[] complete){
        string folder=tmp.Folder("Show");
        byte[] data=Fixtures.Pattern(total);
        string final=Path.Combine(folder,name);
        File.WriteAllBytes(final+".!qB",data);
        int pieces=(total+pieceSize-1)/pieceSize;
        var backing=new Backing{States=Fixtures.States(pieces,complete)};
        var target=new StreamTarget("b".PadRight(40,'b'),name,0,total,pieceSize,pieces);
        var session=new StreamSession(target,tmp.Lib,folder,ct=>backing.Read(ct));
        var server=new StreamServer(h=>h==target.Hash?session:null);
        session.Url=server.UrlFor(target);
        return (session,server,data,backing,session.Url!);
    }

    internal static async Task Run(){
        const int Size=1<<20,Piece=64<<10;
        using var tmp=new Tmp();
        var (session,server,data,backing,url)=await Setup(tmp,"video.mkv",Piece,Size,Enumerable.Range(0,8).ToArray());
        try{
            // ---- 206 for a fully verified range, full length in Content-Range.
            using(var r=await Send(url,HttpMethod.Get,"bytes=0-262143")){
                Check(r.StatusCode==HttpStatusCode.PartialContent,"range request returns 206");
                Check(r.Content.Headers.ContentRange?.ToString()=="bytes 0-262143/1048576","206 advertises the full file size in Content-Range");
                Check(r.Content.Headers.ContentLength==262144,"206 Content-Length is the requested length");
                Check(r.Headers.TryGetValues("Accept-Ranges",out var ar)&&ar.Single()=="bytes","206 advertises Accept-Ranges: bytes");
                Check(r.Content.Headers.ContentType?.MediaType=="video/x-matroska","MKV content type is advertised");
                var body=await r.Content.ReadAsByteArrayAsync();
                Check(body.SequenceEqual(Slice(data,0,262144)),"206 body is exactly the requested verified bytes");
            }
            // ---- a not-yet-downloaded range must wait; state 1 is not readable either.
            backing.States[9]=1;
            var pending=await Send(url,HttpMethod.Get,"bytes=600000-600100");
            using var pendingResponse=pending;
            var pendingBody=pending.Content.ReadAsByteArrayAsync();
            await Task.Delay(350);
            Check(!pendingBody.IsCompleted,"body for a state-1 piece stays pending");
            Check(session.Waiting>=1&&session.Label()=="正在缓冲","waiting on an active download reports 正在缓冲");
            backing.State="stoppedDL";
            await Task.Delay(260);
            Check(session.Label()=="等待数据","a waiting request on a paused task reports 等待数据");
            backing.State="downloading";
            backing.States[9]=2;
            Check(pending.StatusCode==HttpStatusCode.PartialContent,"pending request returned 206 headers while waiting for the piece");
            Check(pending.Content.Headers.ContentRange?.ToString()=="bytes 600000-600100/1048576","pending 206 keeps the requested range");
            Check((await pendingBody.WaitAsync(TimeSpan.FromSeconds(8))).SequenceEqual(Slice(data,600000,101)),"pending 206 serves the exact bytes once verified");
            // ---- rename from "!qB" to the final name while pieces advance.
            File.Move(Path.Combine(tmp.Folder("Show"),"video.mkv.!qB"),Path.Combine(tmp.Folder("Show"),"video.mkv"));
            backing.States[10]=2;
            using(var r=await Send(url,HttpMethod.Get,"bytes=655460-655559")){
                Check(r.StatusCode==HttpStatusCode.PartialContent&&(await r.Content.ReadAsByteArrayAsync()).SequenceEqual(Slice(data,655460,100)),
                    "final name is resolved after qB removes the !qB suffix");
            }
            // ---- move to another folder inside the library, then continue the same URL.
            string moved=tmp.Folder("Moved");
            File.Move(Path.Combine(tmp.Folder("Show"),"video.mkv"),Path.Combine(moved,"video.mkv"));
            session.SetFolder(moved);
            backing.States[11]=2;
            using(var r=await Send(url,HttpMethod.Get,"bytes=720996-721095")){
                Check(r.StatusCode==HttpStatusCode.PartialContent&&(await r.Content.ReadAsByteArrayAsync()).SequenceEqual(Slice(data,720996,100)),
                    "a moved file is served from the updated library folder");
            }
            // ---- HEAD, 416, bad token/hash, POST, suffix and multi-range.
            using(var r=await Send(url,HttpMethod.Head,null)){
                Check(r.StatusCode==HttpStatusCode.OK&&r.Content.Headers.ContentLength==Size,"HEAD reports the full length without a body");
                Check((await r.Content.ReadAsByteArrayAsync()).Length==0,"HEAD sends no body");
            }
            using(var r=await Send(url,HttpMethod.Get,"bytes=2097152-")){
                Check(r.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable&&r.Content.Headers.ContentRange?.ToString()=="bytes */1048576","past-the-end range returns 416 with total length");
            }
            string badToken=System.Text.RegularExpressions.Regex.Replace(url,"/miku/[0-9a-f]+/","/miku/00000000000000000000000000000000/");
            using(var r=await Send(badToken,HttpMethod.Get,null))Check(r.StatusCode==HttpStatusCode.NotFound,"unknown token returns 404");
            string badHash=System.Text.RegularExpressions.Regex.Replace(url,"/[0-9a-f]{40}/","/"+new string('c',40)+"/");
            using(var r=await Send(badHash,HttpMethod.Get,null))Check(r.StatusCode==HttpStatusCode.NotFound,"unknown task hash returns 404");
            using(var r=await Send(url,HttpMethod.Post,null))Check(r.StatusCode==HttpStatusCode.MethodNotAllowed,"mutation methods are rejected with 405");
            backing.Progress=1;
            using(var r=await Send(url,HttpMethod.Get,"bytes=-100")){
                Check(r.StatusCode==HttpStatusCode.PartialContent&&r.Content.Headers.ContentRange?.ToString()=="bytes 1048476-1048575/1048576","suffix range resolves against the full length");
                Check((await r.Content.ReadAsByteArrayAsync()).SequenceEqual(Slice(data,Size-100,100)),"suffix range serves the tail bytes");
            }
            using(var r=await Send(url,HttpMethod.Get,"bytes=0-9,20-29")){
                Check(r.StatusCode==HttpStatusCode.OK&&(await r.Content.ReadAsByteArrayAsync()).SequenceEqual(data),"multi-range is ignored with a full 200 response");
            }
        }finally{server.Dispose();session.Dispose();}

        // ---- open-ended range: bytes are released chunk by chunk, never ahead of verification.
        using var tmp2=new Tmp();
        var (s2,srv2,d2,b2,u2)=await Setup(tmp2,"video.mkv",Piece,Size,Enumerable.Range(0,4).ToArray());
        try{
            using var r=await Send(u2,HttpMethod.Get,"bytes=0-");
            Check(r.StatusCode==HttpStatusCode.PartialContent&&r.Content.Headers.ContentRange?.ToString()=="bytes 0-1048575/1048576","open-ended range is a 206 with full remaining length");
            using var stream=await r.Content.ReadAsStreamAsync();
            var first=await ReadExact(stream,256<<10);
            Check(first.SequenceEqual(Slice(d2,0,256<<10)),"first 256 KiB are served from the verified prefix");
            // Rename while the response is still open; the next chunk must come from the final name.
            File.Move(Path.Combine(tmp2.Folder("Show"),"video.mkv.!qB"),Path.Combine(tmp2.Folder("Show"),"video.mkv"));
            var b1=new byte[1];
            var probe1=stream.ReadAsync(b1,0,1);
            await Task.Delay(350);
            Check(!probe1.IsCompleted&&s2.Waiting>=1,"open-ended response waits at the next unverified piece");
            b2.States[4]=b2.States[5]=b2.States[6]=b2.States[7]=2;
            var one=await probe1.WaitAsync(TimeSpan.FromSeconds(8));
            Check(one==1&&b1[0]==d2[256<<10],"the next byte arrives after the next piece is verified");
            var rest=await ReadExact(stream,(256<<10)-1);
            Check(rest.SequenceEqual(Slice(d2,(256<<10)+1,(256<<10)-1)),"renamed file continues the same open response");
            var b2byte=new byte[1];
            var probe2=stream.ReadAsync(b2byte,0,1);
            await Task.Delay(350);
            Check(!probe2.IsCompleted,"response stops again before the last unverified pieces");
            b2.States[8]=b2.States[9]=b2.States[10]=b2.States[11]=b2.States[12]=b2.States[13]=b2.States[14]=b2.States[15]=2;
            var tailOne=await probe2.WaitAsync(TimeSpan.FromSeconds(8));
            var tail=await ReadExact(stream,(1<<19)-1);
            Check(tailOne==1&&b2byte[0]==d2[512<<10]&&tail.SequenceEqual(Slice(d2,(512<<10)+1,(1<<19)-1)),"last chunk is served after the remaining pieces are verified");
            // Re-read the whole stream from a new request to verify integrity.
            using var full=await Send(u2,HttpMethod.Get,"bytes=0-");
            Check((await full.Content.ReadAsByteArrayAsync()).SequenceEqual(d2),"open-ended stream reassembles to the original bytes");
        }finally{srv2.Dispose();s2.Dispose();}

        // ---- closing the player while it waits must release the waiting count.
        using var tmp3=new Tmp();
        var (s3,srv3,d3,b3,u3)=await Setup(tmp3,"video.mkv",Piece,Size,Enumerable.Range(0,4).ToArray());
        try{
            using(var client=new HttpClient(new HttpClientHandler{UseProxy=false})){
                var req=new HttpRequestMessage(HttpMethod.Get,u3);
                req.Headers.TryAddWithoutValidation("Range","bytes=0-");
                var resp=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead);
                using var stream=await resp.Content.ReadAsStreamAsync();
                await ReadExact(stream,256<<10);
                var pendingRead=stream.ReadAsync(new byte[1],0,1);
                await Task.Delay(300);
                Check(s3.Waiting>=1,"client is waiting at an unverified piece");
                resp.Dispose();
                long until=Environment.TickCount64+3000;
                while(s3.Waiting>0&&Environment.TickCount64<until)await Task.Delay(80);
                Check(s3.Waiting==0,"closing the player releases the waiting request");
            }
        }finally{srv3.Dispose();s3.Dispose();}

        // ---- a stale same-named final file must not shadow the verified !qB data.
        using var tmp4=new Tmp();
        var (s4,srv4,d4,b4,u4)=await Setup(tmp4,"video.mkv",Piece,Size,Enumerable.Range(0,16).ToArray());
        try{
            string folder4=tmp4.Folder("Show");
            byte[] stale=Enumerable.Repeat((byte)0xEE,Size).ToArray();
            File.WriteAllBytes(Path.Combine(folder4,"video.mkv"),stale);
            using(var r=await Send(u4,HttpMethod.Get,"bytes=100-199")){
                var body=await r.Content.ReadAsByteArrayAsync();
                Check(r.StatusCode==HttpStatusCode.PartialContent&&body.SequenceEqual(Slice(d4,100,100)),
                    "an incomplete torrent prefers the verified !qB file over a stale final file");
            }
            b4.Progress=1;
            byte[] final=Enumerable.Repeat((byte)0x11,Size).ToArray();
            File.WriteAllBytes(Path.Combine(folder4,"video.mkv"),final);
            await Task.Delay(300); // let the 150 ms piece-state cache expire
            using(var r=await Send(u4,HttpMethod.Get,"bytes=100-199")){
                var body=await r.Content.ReadAsByteArrayAsync();
                Check(r.StatusCode==HttpStatusCode.PartialContent&&body.SequenceEqual(Slice(final,100,100)),
                    "a completed torrent prefers the final file");
            }
        }finally{srv4.Dispose();s4.Dispose();}
    }
}
