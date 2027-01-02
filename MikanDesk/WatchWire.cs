using System.Net.WebSockets;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

record WatchHello(string Role,string Series,string Resource="",int Episode=0,Guid Room=default,ushort Port=0,string Name="");
record WatchListing(Guid Room,int Episode,int Guests,string Name);
static class WatchNames {
    internal static bool Valid(string? value)=>value is {Length:>0 and <=20}&&value==value.Trim()&&
        value.EnumerateRunes().Count()<=10&&value.EnumerateRunes().All(r=>
            Rune.IsLetterOrDigit(r)||r.Value is ' ' or '_' or '-' or '·' or >=0x1F300 and <=0x1FAFF)&&
        value.EnumerateRunes().Any(r=>Rune.IsLetterOrDigit(r)||r.Value>=0x1F300);
    internal static string Display(WatchListing row,WatchListing[] rows)=>
        rows.Count(r=>string.Equals(r.Name,row.Name,StringComparison.OrdinalIgnoreCase))>1
        ?row.Name+" · "+row.Room.ToString("N")[..4].ToUpperInvariant():row.Name;
}
record WatchTick(long Position,bool Playing,string[]? Peers=null);
record WatchReceipt(int Guests,string[]? Peers);
static class WatchEndpoint {
    internal static bool Allowed(System.Net.IPEndPoint ep){
        if(ep.Port<1024)return false;
        var b=ep.Address.GetAddressBytes();
        return b.Length==4&&b[0] is >0 and <224 and not (10 or 127)
            &&!(b[0]==100&&b[1] is >=64 and <=127)
            &&!(b[0]==169&&b[1]==254)
            &&!(b[0]==172&&b[1] is >=16 and <=31)
            &&!(b[0]==192&&(b[1] is 0 or 168||b[1]==88&&b[2]==99))
            &&!(b[0]==198&&(b[1] is 18 or 19||b[1]==51&&b[2]==100))
            &&!(b[0]==203&&b[1]==0&&b[2]==113);
    }
}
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
        var buffer=new byte[8192];
        int used=0;
        while(used<buffer.Length){
            var frame=await socket.ReceiveAsync(buffer.AsMemory(used),deadline.Token);
            if(frame.MessageType!=WebSocketMessageType.Text)throw new IOException("共享已结束");
            used+=frame.Count;
            if(frame.EndOfMessage)return JsonSerializer.Deserialize<T>(buffer.AsSpan(0,used))??throw new InvalidDataException();
        }
        throw new InvalidDataException();
    }
    internal static async Task<WatchListing[]> List(Uri service,string series,CancellationToken token){
        using var socket=await Connect(service,new("list",series),token);
        var rows=await Read<WatchListing[]>(socket,token);
        if(rows.Length>24||rows.Any(r=>r==null||!WatchNames.Valid(r.Name)||r.Room==Guid.Empty||r.Episode is <0 or >99999||r.Guests is <0 or >9))
            throw new InvalidDataException();
        return rows;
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
