using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

// Discovery supplies the endpoint and ephemeral certificate pin. No
// media paths, qB credentials or player command strings on this connection.
sealed class WatchListener : IAsyncDisposable {
    readonly TcpListener listener;
    readonly ECDsa key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    readonly X509Certificate2 certificate;
    readonly byte[] secret=RandomNumberGenerator.GetBytes(16);
    readonly WatchRoom pair;
    readonly CancellationTokenSource stop=new();
    readonly SemaphoreSlim slots=new(16);
    readonly ushort peerPort;
    internal IPEndPoint Endpoint=>(IPEndPoint)listener.LocalEndpoint;
    internal string Code=>Convert.ToBase64String([..certificate.GetCertHash(HashAlgorithmName.SHA256),..secret]);
    internal event Action<IPEndPoint>? Peer;

    internal WatchListener(IPEndPoint local,WatchRoom pair,ushort peerPort){
        this.pair=pair;
        this.peerPort=peerPort;
        var request=new CertificateRequest("CN=miku-watch",key,HashAlgorithmName.SHA256);
        using var generated=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(1));
        // Windows Schannel rejects ephemeral keys. Default key lifetime is
        // scoped to this imported certificate, without PersistKeySet.
        var pfx=generated.Export(X509ContentType.Pfx);
        try{certificate=X509CertificateLoader.LoadPkcs12(pfx,null);}
        finally{CryptographicOperations.ZeroMemory(pfx);}
        listener=new(local);
        listener.Start(16);
        Completion=Task.Run(()=>Accept(stop.Token));
    }
    internal Task Completion {get;}
    async Task Accept(CancellationToken token){
        var active=new List<Task>();
        try{
            while(!token.IsCancellationRequested){
                var client=await listener.AcceptTcpClientAsync(token);
                if(!slots.Wait(0)){client.Dispose();continue;}
                active.RemoveAll(t=>t.IsCompletedSuccessfully);
                active.Add(Handle(client,token));
            }
        }catch(Exception ex) when(token.IsCancellationRequested&&ex is OperationCanceledException or SocketException or ObjectDisposedException){}
        finally{
            await Task.WhenAll(active);
        }
    }

    async Task Handle(TcpClient client,CancellationToken token){
        Guid lease=Guid.Empty;
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(5000);
            var ct=deadline.Token;
            client.NoDelay=true;
            var address=((IPEndPoint)client.Client.RemoteEndPoint!).Address;
            using var tls=new SslStream(client.GetStream());
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=certificate},ct);
            // v2: secret, stable guest nonce, resource digest, qB listening port.
            byte[] hello=new byte[67];
            await tls.ReadExactlyAsync(hello,ct);
            if(hello[0]==2&&CryptographicOperations.FixedTimeEquals(hello.AsSpan(1,16),secret))
                lease=pair.Join(new Guid(hello.AsSpan(17,16)),Convert.ToHexString(hello.AsSpan(33,32)));
            byte[] response=new byte[3];
            if(lease==Guid.Empty){await tls.WriteAsync(response,ct);return;}
            response[0]=1;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(1),peerPort);
            await tls.WriteAsync(response,ct);
            ushort port=BinaryPrimitives.ReadUInt16BigEndian(hello.AsSpan(65));
            byte[] command=new byte[17],state=new byte[17];
            while(true){
                deadline.CancelAfter(5000);
                await tls.ReadExactlyAsync(command,ct);
                var action=(WatchAction)command[0];
                var snapshot=pair.Guest(lease,new(BinaryPrimitives.ReadInt64BigEndian(command.AsSpan(1)),
                    action,BinaryPrimitives.ReadInt64BigEndian(command.AsSpan(9))));
                state[0]=(byte)((snapshot.Playing?1:0)|(snapshot.Connected?2:0)|(snapshot.Closed?4:0));
                BinaryPrimitives.WriteInt64BigEndian(state.AsSpan(1),snapshot.Revision);
                BinaryPrimitives.WriteInt64BigEndian(state.AsSpan(9),snapshot.PositionMs);
                await tls.WriteAsync(state,ct);
                if(snapshot.Closed||!snapshot.Connected)return;
                if(action==WatchAction.Ready&&port!=0&&peerPort!=0){
                    Peer?.Invoke(new(address,port));
                    port=0;
                }
            }
        }catch(Exception ex) when(ex is IOException or AuthenticationException or OperationCanceledException
            or InvalidOperationException or InvalidDataException or SocketException){}
        finally{
            pair.Disconnect(lease);
            client.Dispose();
            slots.Release();
        }
    }

    public async ValueTask DisposeAsync(){
        stop.Cancel();
        listener.Stop();
        await Completion;
        certificate.Dispose();
        key.Dispose();
        slots.Dispose();
        stop.Dispose();
    }
}

// One request in flight. A timeout or partial frame invalidates this stream.
sealed class WatchClient : IDisposable {
    readonly TcpClient socket;
    readonly SslStream tls;
    readonly SemaphoreSlim pending=new(1);
    internal IPEndPoint? Peer {get;private set;}
    WatchClient(TcpClient socket,byte[] code){
        this.socket=socket;
        tls=new(socket.GetStream(),false,(_,cert,_,_)=>cert!=null&&
            CryptographicOperations.FixedTimeEquals(cert.GetCertHash(HashAlgorithmName.SHA256),code.AsSpan(0,32)));
    }
    internal static async Task<WatchClient> Connect(IPEndPoint host,string code,Guid identity,
        StreamTarget target,ushort peerPort,CancellationToken token){
        byte[] bytes=Convert.FromBase64String(code);
        if(bytes.Length!=48)throw new FormatException("共享标识格式有误");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(5000);
        var ct=deadline.Token;
        var socket=new TcpClient(host.AddressFamily){NoDelay=true};
        WatchClient? client=null;
        try{
            await socket.ConnectAsync(host,ct);
            client=new(socket,bytes);
            await client.tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost="miku-watch"},ct);
            byte[] hello=new byte[67];
            hello[0]=2;
            bytes.AsSpan(32).CopyTo(hello.AsSpan(1));
            identity.TryWriteBytes(hello.AsSpan(17));
            Convert.FromHexString(WatchResource.Id(target)).CopyTo(hello,33);
            BinaryPrimitives.WriteUInt16BigEndian(hello.AsSpan(65),peerPort);
            await client.tls.WriteAsync(hello,ct);
            byte[] response=new byte[3];
            await client.tls.ReadExactlyAsync(response,ct);
            if(response[0]!=1)throw new InvalidDataException("共享标识、资源或观看席位不匹配");
            ushort port=BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(1));
            if(peerPort!=0&&port!=0)client.Peer=new(host.Address,port);
            return client;
        }catch{
            client?.Dispose();
            socket.Dispose();
            throw;
        }
    }

    internal async Task<WatchState> Send(WatchCommand command,CancellationToken token){
        if(!Enum.IsDefined(command.Action))throw new ArgumentException("无效的同步指令");
        await pending.WaitAsync(token);
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(5000);
            byte[] frame=new byte[17];
            frame[0]=(byte)command.Action;
            BinaryPrimitives.WriteInt64BigEndian(frame.AsSpan(1),command.Sequence);
            BinaryPrimitives.WriteInt64BigEndian(frame.AsSpan(9),command.PositionMs);
            await tls.WriteAsync(frame,deadline.Token);
            await tls.ReadExactlyAsync(frame,deadline.Token);
            return new(BinaryPrimitives.ReadInt64BigEndian(frame.AsSpan(1)),
                BinaryPrimitives.ReadInt64BigEndian(frame.AsSpan(9)),(frame[0]&1)!=0,(frame[0]&2)!=0,(frame[0]&4)!=0);
        }catch{Dispose();throw;}
        finally{pending.Release();}
    }
    public void Dispose(){tls.Dispose();socket.Dispose();}
}
