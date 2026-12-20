using System.Text;

// Walk bounded EBML containers. Only timestamps are needed, never decode media or attachments.
static class Matroska {
    internal static int[][] Tracks(string file,CancellationToken token){
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
        long scale=1000000;
        var tracks=new Dictionary<long,List<int>>();
        HashSet<long> pgs=[];
        int remaining=1500000;
        long Number(int count,long value=0){
            if(count is <0 or >8)throw new InvalidDataException();
            for(int i=0;i<count;i++){
                int v=stream.ReadByte();
                if(v<0)throw new EndOfStreamException();
                value=(value<<8)|(byte)v;
            }
            return value;
        }
        long Vint(bool id=false,bool size=false){
            long first=Number(1);int mask=128,n=1;
            while(mask>0&&(first&mask)==0){mask>>=1;n++;}
            if(n>(id?4:8))throw new InvalidDataException();
            long value=Number(n-1,id?first:first-mask);
            return size&&value==(1L<<(n*7))-1?-1:value;
        }
        IEnumerable<(long Id,long End)> Children(long limit){
            while(stream.Position<limit){
                token.ThrowIfCancellationRequested();
                if(--remaining<0)throw new InvalidDataException();
                long id=Vint(true),size=Vint(size:true);
                if(size<0&&id!=0x18538067||size>limit-stream.Position||stream.Position>limit)throw new InvalidDataException();
                long end=size<0?limit:stream.Position+size;
                yield return (id,end);
                stream.Position=end;
            }
        }
        long UInt(long end)=>Number(checked((int)(end-stream.Position)));
        void Track(long end){
            long id=0;bool text=false,graphics=false;
            foreach(var (key,stop) in Children(end)){
                if(key==0xD7)id=UInt(stop);
                if(key==0x86&&stop-stream.Position<=32){
                    byte[] codec=new byte[stop-stream.Position];stream.ReadExactly(codec);
                    string type=Encoding.ASCII.GetString(codec);
                    graphics=type=="S_HDMV/PGS";
                    text=type is "S_TEXT/ASS" or "S_TEXT/SSA" or "S_TEXT/UTF8" or "S_TEXT/WEBVTT" or "S_HDMV/PGS" or "S_VOBSUB";
                }
            }
            if(id>0&&text&&tracks.Count<24&&tracks.TryAdd(id,[])&&graphics)pgs.Add(id);
        }
        void Block(long end,long start){
            if(end-stream.Position<4)return;
            long id=Vint();
            if(!tracks.TryGetValue(id,out var times)||times.Count>=3000||end-stream.Position<3)return;
            long ms=checked((start+(short)Number(2))*scale)/1000000;
            // PGS clear frames have zero composition objects and are not dialogue onsets.
            if(pgs.Contains(id)){
                if(end-stream.Position<15||(Number(1)&6)!=0)return;
                Span<byte> header=stackalloc byte[14];
                if(Number(1)==0x78){
                    stream.Position--;
                    // Matroska zlib content compression. Bound input and inflate just the PCS header.
                    var bytes=new byte[Math.Min(512,end-stream.Position)];
                    stream.ReadExactly(bytes);
                    using var packed=new MemoryStream(bytes);
                    using var z=new System.IO.Compression.ZLibStream(packed,System.IO.Compression.CompressionMode.Decompress);
                    z.ReadExactly(header);
                }else{stream.Position--;stream.ReadExactly(header);}
                if(header[0]!=0x16||header[1]==0&&header[2]<11||header[13]==0)return;
            }
            if(ms is >=0 and <36000000)times.Add((int)ms);
        }
        foreach(var (id,end) in Children(stream.Length)){
            if(id!=0x18538067)continue;
            foreach(var (key,limit) in Children(end)){
                if(key==0x1549A966){
                    foreach(var (tag,stop) in Children(limit))if(tag==0x2AD7B1)scale=UInt(stop);
                }else if(key==0x1654AE6B){
                    foreach(var (tag,stop) in Children(limit))if(tag==0xAE)Track(stop);
                }else if(key==0x1F43B675){
                    if(tracks.Count==0)break;
                    long start=0;
                    foreach(var (tag,stop) in Children(limit)){
                        if(tag==0xE7)start=UInt(stop);
                        else if(tag==0xA3)Block(stop,start);
                        else if(tag==0xA0)foreach(var (sub,last) in Children(stop))if(sub==0xA1)Block(last,start);
                    }
                }
            }
            break;
        }
        return tracks.Values.Select(t=>t.Distinct().Order().Take(2000).ToArray()).Where(a=>a.Length>=60).ToArray();
    }
}
