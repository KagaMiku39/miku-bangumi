using System.Net.WebSockets;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

record WatchHello(string Role,string Series,string Resource="",int Episode=0,Guid Room=default);
record WatchListing(Guid Room,int Episode,int Guests);
record WatchTick(long Position,bool Playing);
static class WatchWire {
    internal static string Series(string id)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("miku-series-v1/"+id)));
    internal static async Task Send<T>(WebSocket socket,T value,CancellationToken token){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(3500);
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value),WebSocketMessageType.Text,true,deadline.Token);
    }
    internal static async Task<T> Read<T>(WebSocket socket,CancellationToken token) where T:class{
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(6000);
        var buffer=new byte[4096];
        int used=0;
        while(used<buffer.Length){
            var frame=await socket.ReceiveAsync(buffer.AsMemory(used),deadline.Token);
            if(frame.MessageType!=WebSocketMessageType.Text)throw new IOException("共享已结束");
            used+=frame.Count;
            if(frame.EndOfMessage)return JsonSerializer.Deserialize<T>(buffer.AsSpan(0,used))??throw new InvalidDataException();
        }
        throw new InvalidDataException();
    }
    internal static async Task<ClientWebSocket> Connect(Uri service,WatchHello hello,CancellationToken token){
        if(service.Scheme!="wss"&&!(service.Scheme=="ws"&&service.IsLoopback))throw new InvalidOperationException("同步服务需要安全连接");
        var socket=new ClientWebSocket();
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(8000);
            await socket.ConnectAsync(service,deadline.Token);
            await Send(socket,hello,deadline.Token);
            return socket;
        }catch{socket.Dispose();throw;}
    }
}
