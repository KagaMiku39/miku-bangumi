using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

// REQ-042: same-machine streaming for an unfinished built-in qB task.
// The player never reads the preallocated file directly. A loopback-only HTTP
// range server serves bytes only from pieces qB reports as verified (state 2),
// waits while the next range is still downloading, and resolves the final or
// ".<ext>.!qB" name on every read so qB can rename/move the file freely.
sealed record StreamTarget(string Hash,string Name,long FileOffset,long FileSize,int PieceSize,int PieceCount);
sealed record StreamBacking(int[] PieceStates,string TorrentState,double Progress,bool SeqDl=false,bool FirstLast=false);
sealed record StreamReadiness(bool Playable,string Kind,long Prefix,long Required,long Window,string Reason,bool IndexReady,bool IndexKnown,bool Supported);
sealed record StreamStart(bool Started,string Message);
sealed class StreamPolicy {
    internal bool SeqOriginal,FirstOriginal,SeqChanged,FirstChanged;
    internal bool SeqUserTouched,FirstUserTouched;
    internal bool SeqApplied=true,FirstApplied=true;
}

static class StreamErrors {
    internal static bool Transient(Exception ex)=>ex is HttpRequestException or System.Text.Json.JsonException or IOException
        or TaskCanceledException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}

static class StreamProbe {
    internal const int Chunk=256*1024;
    internal const long MinWindow=4L<<20,MaxWindow=64L<<20,DefaultWindow=8L<<20,MinCluster=64<<10;
    internal static bool IsVideo(string name)=>Path.GetExtension(name).ToLowerInvariant() is ".mkv" or ".webm" or ".mp4" or ".m4v" or ".ts";
    internal static bool ActiveState(string state)=>state is "downloading" or "forcedDL" or "checkingDL" or "checkingResumeData";
    internal static string Label(bool completed,bool playable,int waiting,string state){
        if(completed)return "已完成";
        if(playable&&waiting==0)return "可播放";
        return ActiveState(state)?"正在缓冲":"等待数据";
    }
    static bool ValidStates(int[] states,int count)=>states.Length==count&&states.All(v=>v is 0 or 1 or 2);
    internal static bool RangeComplete(StreamTarget t,int[] states,long fileOffset,long length){
        if(length<=0)return true;
        if(!ValidStates(states,t.PieceCount))return false;
        if(fileOffset<0||fileOffset+length>t.FileSize)return false;
        long start=t.FileOffset+fileOffset,end=start+length-1,torrent=(long)t.PieceSize*t.PieceCount;
        if(start<0||end>=torrent)return false;
        int first=(int)(start/t.PieceSize),last=(int)(end/t.PieceSize);
        for(int i=first;i<=last;i++)if(states[i]!=2)return false;
        return true;
    }
    internal static long VerifiedPrefix(StreamTarget t,int[] states){
        if(!ValidStates(states,t.PieceCount))return 0;
        long torrentEnd=t.FileOffset+t.FileSize;
        int p=(int)(t.FileOffset/t.PieceSize);
        while(p<states.Length&&(long)p*t.PieceSize<torrentEnd&&states[p]==2)p++;
        return Math.Clamp((long)p*t.PieceSize-t.FileOffset,0,t.FileSize);
    }
    // Target for the first buffer: ten seconds at the average bitrate estimated
    // from the container duration, bounded for 1080p-sized files and small files.
    internal static long Window(long fileSize,double seconds){
        if(fileSize<=0)return 1;
        long w=DefaultWindow;
        if(seconds>0.5)w=(long)Math.Clamp(fileSize/seconds*10,MinWindow,MaxWindow);
        w=Math.Min(w,Math.Max(1L<<20,fileSize/2));
        return Math.Clamp(w,1,fileSize);
    }
    internal static StreamTarget? BuildTarget(string hash,TorrentProperties? props,TorrentFile[] files,out string error){
        error="";
        if(props==null||props.piece_size<16*1024||props.piece_size>(64<<20)||props.total_size<=0||props.pieces_num<=0){
            error="任务文件信息不完整，无法确认可读片段，将继续普通下载。";return null;
        }
        if((props.total_size+props.piece_size-1)/props.piece_size!=props.pieces_num){
            error="任务分片信息不一致，无法确认可读片段，将继续普通下载。";return null;
        }
        if(files.Length==0||files.Length>65536){error="任务文件列表为空或异常，将继续普通下载。";return null;}
        var rows=files.OrderBy(f=>f.index).ToArray();
        for(int i=0;i<rows.Length;i++)if(rows[i].index!=i){error="任务文件索引不连续，无法确认文件位置，将继续普通下载。";return null;}
        long sum=0;
        foreach(var f in rows){
            if(f.size<0||sum+f.size>props.total_size){error="任务文件大小与总分片不一致，无法确认可读片段，将继续普通下载。";return null;}
            sum+=f.size;
        }
        if(sum!=props.total_size){error="任务文件大小与总分片不一致，无法确认可读片段，将继续普通下载。";return null;}
        long offset=0;TorrentFile? pick=null;long pickOffset=0;
        foreach(var f in rows){
            if(f.priority>0&&f.size>0&&IsVideo(f.name)&&StreamFiles.SafeRelative(f.name,out _)){
                if(pick==null||f.size>pick.size||(f.size==pick.size&&f.index<pick.index)){pick=f;pickOffset=offset;}
            }
            offset+=f.size;
        }
        if(pick==null){error="任务没有已选中的视频文件，无法边下边看，将继续普通下载。";return null;}
        StreamFiles.SafeRelative(pick.name,out string name);
        return new StreamTarget(hash.ToLowerInvariant(),name,pickOffset,pick.size,(int)props.piece_size,(int)props.pieces_num);
    }

    static int ReadVerified(StreamTarget t,int[] states,StreamView view,long offset,int count,out byte[] bytes){
        bytes=[];
        if(offset<0||count<0||offset+count>t.FileSize)return 2;
        if(!RangeComplete(t,states,offset,count))return 1;
        var data=view.Read(offset,count);
        if(data==null||data.Length!=count)return 1;
        bytes=data;return 0;
    }
    static StreamReadiness Ready(string kind,long prefix,long required,long window,bool indexReady,bool indexKnown)
        =>new(true,kind,prefix,required,window,"",indexReady,indexKnown,true);
    static StreamReadiness Wait(string kind,long prefix,string reason,bool indexReady=false,bool indexKnown=false)
        =>new(false,kind,prefix,0,0,reason,indexReady,indexKnown,true);
    static StreamReadiness Unsupported(string kind,long prefix,string reason)
        =>new(false,kind,prefix,0,0,reason,false,false,false);

    internal static StreamReadiness Evaluate(StreamTarget t,int[] states,StreamView view){
        long prefix=VerifiedPrefix(t,states);
        try{
            switch(Path.GetExtension(t.Name).ToLowerInvariant()){
                case ".mkv":case ".webm":return EvaluateMatroska(t,states,view,prefix);
                case ".mp4":case ".m4v":return EvaluateMp4(t,states,view,prefix);
                case ".ts":return EvaluateTs(t,states,view,prefix);
                default:return Unsupported("",prefix,"该格式不支持边下边看，将继续下载，完成后可播放。");
            }
        }catch(Exception ex)when(ex is IndexOutOfRangeException or ArgumentOutOfRangeException or ArgumentException or OverflowException or InvalidDataException or DecoderFallbackException or NotSupportedException){
            // Verified bytes can still be a corrupt container. Never let a
            // malformed header escape and freeze the UI or leak a session.
            return Unsupported("",prefix,"文件容器结构异常，将继续下载，完成后可播放。");
        }
    }

    // ---- minimal EBML/Matroska walk: header, Info, Tracks, first Cluster, optional Cues position ----
    static bool Vint(byte[] data,int offset,int limit,out long value,out int used,bool id=false){
        value=0;used=0;
        if(offset<0||offset>=limit)return false;
        int first=data[offset],mask=0x80,n=1;
        while(mask>0&&(first&mask)==0){mask>>=1;n++;}
        if(n>(id?4:8)||offset+n>limit)return false;
        long v=id?first:first-mask;
        for(int i=1;i<n;i++)v=(v<<8)|data[offset+i];
        if(!id&&n>=1&&v==(1L<<(7*n))-1)v=-1; // EBML unknown size
        used=n;value=v;return true;
    }
    static int ElementHeader(StreamTarget t,int[] states,StreamView view,long pos,out long id,out long size,out int header){
        id=0;size=0;header=0;
        if(pos<0||pos>=t.FileSize)return 2;
        int count=(int)Math.Min(12,t.FileSize-pos);
        int st=ReadVerified(t,states,view,pos,count,out var b);
        if(st!=0)return st;
        if(!Vint(b,0,count,out id,out int a,true))return 2;
        if(!Vint(b,a,count,out size,out int c))return 2;
        header=a+c;return 0;
    }
    static StreamReadiness EvaluateMatroska(StreamTarget t,int[] states,StreamView view,long prefix){
        const string K="mkv";
        int st=ElementHeader(t,states,view,0,out long id,out long size,out int hl);
        if(st==1)return Wait(K,prefix,"等待容器头与起始片段");
        if(st!=0||id!=0x1A45DFA3)return Unsupported(K,prefix,"文件不是可识别的 MKV/WebM，将继续下载，完成后可播放。");
        if(size<0||hl+size>t.FileSize)return Unsupported(K,prefix,"MKV 容器头异常，将继续下载，完成后可播放。");
        long ebmlEnd=hl+size;
        if(!RangeComplete(t,states,0,ebmlEnd))return Wait(K,prefix,"等待容器头与起始片段");
        var head=view.Read(0,(int)ebmlEnd);
        if(head==null)return Wait(K,prefix,"等待容器头与起始片段");
        string doc="";long hp=hl;
        while(hp<ebmlEnd){
            if(!Vint(head,(int)hp,(int)ebmlEnd,out long cid,out int a,true))break;
            if(!Vint(head,(int)(hp+a),(int)ebmlEnd,out long csize,out int c))break;
            long cs=hp+a+c;if(csize<0||cs+csize>ebmlEnd)break;
            if(cid==0x4282&&csize<=64)doc=Encoding.ASCII.GetString(head,(int)cs,(int)csize);
            hp=cs+csize;
        }
        if(doc is not ("matroska" or "webm"))return Unsupported(K,prefix,"MKV/WebM 文档类型异常，将继续下载，完成后可播放。");
        long pos=ebmlEnd;
        st=ElementHeader(t,states,view,pos,out id,out size,out hl);
        if(st==1)return Wait(K,prefix,"等待容器头与起始片段");
        if(st!=0||id!=0x18538067)return Unsupported(K,prefix,"未找到 MKV 分段，将继续下载，完成后可播放。");
        long segStart=pos+hl,segEnd=size<0?t.FileSize:segStart+size;
        if(segEnd>t.FileSize)return Unsupported(K,prefix,"MKV 分段长度异常，将继续下载，完成后可播放。");
        bool info=false,tracks=false,video=false,indexKnown=false,indexReady=false;
        double seconds=0;long cluster=-1,cues=-1;
        long p=segStart;int guard=0;
        while(p<segEnd&&guard++<20000){
            st=ElementHeader(t,states,view,p,out id,out size,out hl);
            if(st==1)return Wait(K,prefix,"等待容器头与起始片段");
            if(st!=0)return Unsupported(K,prefix,"MKV 子元素异常，将继续下载，完成后可播放。");
            if(id==0x1F43B675){cluster=p;break;}
            if(size<0)return Unsupported(K,prefix,"MKV 子元素长度未知，将继续下载，完成后可播放。");
            long data=p+hl,end=data+size;
            if(end>segEnd||end>t.FileSize)return Unsupported(K,prefix,"MKV 子元素越界，将继续下载，完成后可播放。");
            if(id==0x1549A966){
                if(size>4<<20)return Unsupported(K,prefix,"MKV 信息元素过大，将继续下载，完成后可播放。");
                if(!RangeComplete(t,states,p,end-p))return Wait(K,prefix,"等待容器头与起始片段");
                var dataBytes=view.Read(p,(int)(end-p));if(dataBytes==null)return Wait(K,prefix,"等待容器头与起始片段");
                ParseInfo(dataBytes,(int)hl,out long scale,out double raw);
                seconds=raw*scale/1e9;if(!(seconds>0)||double.IsNaN(seconds)||double.IsInfinity(seconds))seconds=0;
                info=true;
            }else if(id==0x1654AE6B){
                if(size>4<<20)return Unsupported(K,prefix,"MKV 轨道元素过大，将继续下载，完成后可播放。");
                if(!RangeComplete(t,states,p,end-p))return Wait(K,prefix,"等待容器头与起始片段");
                var dataBytes=view.Read(p,(int)(end-p));if(dataBytes==null)return Wait(K,prefix,"等待容器头与起始片段");
                video=ParseTracks(dataBytes,(int)hl);
                tracks=true;
            }else if(id==0x114D9B74){
                if(size<=1<<20&&RangeComplete(t,states,p,end-p)){
                    var dataBytes=view.Read(p,(int)(end-p));
                    if(dataBytes!=null&&ParseSeekHead(dataBytes,(int)hl,out long cuesPos)){cues=segStart+cuesPos;indexKnown=true;}
                }
            }else if(id==0x1C53BB6B){cues=p;indexKnown=true;}
            p=end;
        }
        if(cues>=0){
            int cs=ElementHeader(t,states,view,cues,out long cid,out _,out _);
            indexReady=cs==0&&cid==0x1C53BB6B;
        }
        if(cluster<0){
            if(p>=segEnd)return Unsupported(K,prefix,"MKV 中未找到视频簇，将继续下载，完成后可播放。");
            return Wait(K,prefix,"等待容器头与起始片段",indexReady,indexKnown);
        }
        if(!info||!tracks||!video)return Unsupported(K,prefix,"MKV 缺少可播放的视频轨道或轨道信息不完整，将继续下载，完成后可播放。");
        long window=Window(t.FileSize,seconds);
        long minData=cluster+Math.Min(MinCluster,Math.Max(0,t.FileSize-cluster));
        long required=Math.Min(t.FileSize,Math.Max(window,minData));
        if(prefix<required)return Wait(K,prefix,"等待起始片段",indexReady,indexKnown);
        return Ready(K,prefix,required,window,indexReady,indexKnown);
    }
    static void ParseInfo(byte[] data,int offset,out long scale,out double duration){
        scale=1000000;duration=0;
        int end=data.Length,p=offset;
        while(p+2<=end){
            if(!Vint(data,p,end,out long id,out int a,true))break;
            if(!Vint(data,p+a,end,out long size,out int b))break;
            long start=p+a+b;if(size<0||start+size>end)break;
            if(id==0x2AD7B1&&size is >0 and <=8){
                long v=0;for(int i=0;i<(int)size;i++)v=(v<<8)|data[start+i];
                if(v>0)scale=v;
            }else if(id==0x4489&&size is 4 or 8){
                if(size==4)duration=BitConverter.Int32BitsToSingle((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)start,4)));
                else duration=BitConverter.Int64BitsToDouble((long)BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan((int)start,8)));
            }
            p=(int)(start+size);
        }
    }
    static bool ParseTracks(byte[] data,int offset){
        bool video=false;
        int end=data.Length,p=offset;
        while(p+2<=end){
            if(!Vint(data,p,end,out long id,out int a,true))break;
            if(!Vint(data,p+a,end,out long size,out int b))break;
            long start=p+a+b;if(size<0||start+size>end)break;
            if(id==0xAE){
                int q=(int)start,qEnd=(int)(start+size);
                while(q+2<=qEnd){
                    if(!Vint(data,q,qEnd,out long tid,out int ta,true))break;
                    if(!Vint(data,q+ta,qEnd,out long ts,out int tb))break;
                    long ds=q+ta+tb;if(ts<0||ds+ts>qEnd)break;
                    if(tid==0x83&&ts is >0 and <=8){
                        long v=0;for(int i=0;i<(int)ts;i++)v=(v<<8)|data[ds+i];
                        if(v==1)video=true;
                    }
                    q=(int)(ds+ts);
                }
            }
            p=(int)(start+size);
        }
        return video;
    }
    static bool ParseSeekHead(byte[] data,int offset,out long cues){
        cues=-1;
        int end=data.Length,p=offset;
        while(p+2<=end){
            if(!Vint(data,p,end,out long id,out int a,true))break;
            if(!Vint(data,p+a,end,out long size,out int b))break;
            long start=p+a+b;if(size<0||start+size>end)break;
            if(id==0x4DBB){
                int q=(int)start,qEnd=(int)(start+size);long seekId=-1,seekPos=-1;
                while(q+2<=qEnd){
                    if(!Vint(data,q,qEnd,out long tid,out int ta,true))break;
                    if(!Vint(data,q+ta,qEnd,out long ts,out int tb))break;
                    long ds=q+ta+tb;if(ts<0||ds+ts>qEnd)break;
                    if(tid==0x53AB&&ts is >0 and <=4){long v=0;for(int i=0;i<(int)ts;i++)v=(v<<8)|data[ds+i];seekId=v;}
                    else if(tid==0x53AC&&ts is >0 and <=8){long v=0;for(int i=0;i<(int)ts;i++)v=(v<<8)|data[ds+i];seekPos=v;}
                    q=(int)(ds+ts);
                }
                if(seekId==0x1C53BB6B&&seekPos>=0){cues=seekPos;return true;}
            }
            p=(int)(start+size);
        }
        return cues>=0;
    }

    // ---- minimal ISO-BMFF walk: ftyp, moov (anywhere), first mdat; duration from mvhd ----
    static StreamReadiness EvaluateMp4(StreamTarget t,int[] states,StreamView view,long prefix){
        const string K="mp4";
        bool ftyp=false,moovOk=false,moovSeen=false;
        long mdatData=-1;double seconds=0;
        long pos=0;int guard=0;
        while(pos<t.FileSize&&guard++<16384){
            if(t.FileSize-pos<8)break;
            int st=ReadVerified(t,states,view,pos,8,out var hdr);
            if(st==1)break;
            if(st!=0)return Unsupported(K,prefix,"MP4 容器结构异常，将继续下载，完成后可播放。");
            long size=BinaryPrimitives.ReadUInt32BigEndian(hdr);
            string type=Encoding.ASCII.GetString(hdr,4,4);
            if(pos==0&&type!="ftyp")return Unsupported(K,prefix,"MP4 容器头异常，将继续下载，完成后可播放。");
            int hl=8;
            if(size==1){
                st=ReadVerified(t,states,view,pos+8,8,out var ext);
                if(st==1)break;
                if(st!=0)return Unsupported(K,prefix,"MP4 容器结构异常，将继续下载，完成后可播放。");
                size=(long)BinaryPrimitives.ReadUInt64BigEndian(ext);hl=16;
                if(size<16)return Unsupported(K,prefix,"MP4 容器结构异常，将继续下载，完成后可播放。");
            }else if(size==0)size=t.FileSize-pos;
            else if(size<8)return Unsupported(K,prefix,"MP4 容器结构异常，将继续下载，完成后可播放。");
            if(size>t.FileSize-pos)return Unsupported(K,prefix,"MP4 容器结构异常，将继续下载，完成后可播放。");
            long end=pos+size;
            if(type=="ftyp"){
                if(!RangeComplete(t,states,pos,size))break;
                ftyp=true;
            }else if(type=="moov"){
                moovSeen=true;
                if(!RangeComplete(t,states,pos,size))break;
                if(!TryMp4Duration(t,states,view,pos,end,out seconds))return Unsupported(K,prefix,"MP4 索引（moov）异常，将继续下载，完成后可播放。");
                moovOk=true;
            }else if(type=="mdat"){
                if(mdatData<0)mdatData=pos+hl;
            }
            if(moovOk&&mdatData>=0)break;
            pos=end;
        }
        long window=Window(t.FileSize,seconds);
        long required=mdatData<0?t.FileSize:Math.Min(t.FileSize,mdatData+window);
        if(!ftyp||mdatData<0)return Wait(K,prefix,"等待容器头与起始片段",moovOk,moovSeen);
        if(!moovOk)return Wait(K,prefix,"等待 MP4 索引（moov）与起始片段",false,moovSeen);
        if(prefix<required)return Wait(K,prefix,"等待起始片段",true,true);
        return Ready(K,prefix,required,window,true,true);
    }
    static bool TryMp4Duration(StreamTarget t,int[] states,StreamView view,long moov,long moovEnd,out double seconds){
        seconds=0;
        long p=moov+8;
        while(p+8<=moovEnd){
            if(ElementMp4(t,states,view,p,moovEnd,out long size,out string type,out int hl)!=0)return false;
            if(size<hl||p+size>moovEnd)return false;
            if(type=="mvhd"){
                int take=(int)Math.Min(64,size);
                if(take<=hl)return false;
                if(ReadVerified(t,states,view,p,take,out var b)!=0)return false;
                int pay=hl;
                byte version=b[pay];
                if(version==1){
                    if(pay+32>take)return false;
                    uint scale=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(pay+20,4));
                    ulong dur=BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(pay+24,8));
                    if(scale==0||dur==ulong.MaxValue)return false;
                    seconds=dur/(double)scale;return true;
                }
                if(pay+20>take)return false;
                uint s0=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(pay+12,4));
                uint d0=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(pay+16,4));
                if(s0==0||d0==uint.MaxValue)return false;
                seconds=d0/(double)s0;return true;
            }
            p+=size;
        }
        return false;
    }
    static int ElementMp4(StreamTarget t,int[] states,StreamView view,long pos,long limit,out long size,out string type,out int header){
        size=0;type="";header=8;
        int st=ReadVerified(t,states,view,pos,8,out var hdr);
        if(st!=0)return st;
        size=BinaryPrimitives.ReadUInt32BigEndian(hdr);
        type=Encoding.ASCII.GetString(hdr,4,4);
        if(size==1){
            st=ReadVerified(t,states,view,pos+8,8,out var ext);
            if(st!=0)return st;
            size=(long)BinaryPrimitives.ReadUInt64BigEndian(ext);header=16;
        }
        if(size<header||pos+size>limit)return 2;
        return 0;
    }

    static StreamReadiness EvaluateTs(StreamTarget t,int[] states,StreamView view,long prefix){
        const string K="ts";
        int packets=(int)Math.Min(4,t.FileSize/188);
        if(packets==0){
            int tiny=ReadVerified(t,states,view,0,1,out var first);
            if(tiny==1)return Wait(K,prefix,"等待 TS 同步头与起始片段");
            return Unsupported(K,prefix,"TS 文件头异常，将继续下载，完成后可播放。");
        }
        bool sync=true;
        for(int i=0;i<packets&&sync;i++){
            int st=ReadVerified(t,states,view,i*188L,1,out var b);
            if(st==1)return Wait(K,prefix,"等待 TS 同步头与起始片段");
            if(st!=0||b[0]!=0x47){
                if(i==0)return Unsupported(K,prefix,"TS 同步头异常，将继续下载，完成后可播放。");
                sync=false;
            }
        }
        if(!sync)return Unsupported(K,prefix,"TS 包结构异常，将继续下载，完成后可播放。");
        long window=Window(t.FileSize,0),required=Math.Min(t.FileSize,window);
        if(prefix<required)return Wait(K,prefix,"等待起始片段");
        return Ready(K,prefix,required,window,false,false);
    }
}

sealed class StreamView {
    readonly string root,folder,name;
    readonly bool preferPartial;
    internal StreamView(string root,string folder,string name,bool preferPartial=false){this.root=root;this.folder=folder;this.name=name;this.preferPartial=preferPartial;}
    internal byte[]? Read(long offset,int count)=>StreamFiles.TryRead(root,folder,name,offset,count,out var data,preferPartial)?data:null;
}

static class StreamFiles {
    static readonly string[] References=[".en.srt",".eng.srt",".ja.srt",".jpn.srt",".en.ass",".eng.ass",".ja.ass",".jpn.ass"];
    internal static bool SafeRelative(string name,out string normalized){
        normalized="";
        if(string.IsNullOrWhiteSpace(name)||name.Length>1024)return false;
        string n=name.Replace('\\','/').Normalize(NormalizationForm.FormC);
        if(n.StartsWith('/')||n.IndexOf(':')>=0||n.EndsWith('/'))return false;
        foreach(string part in n.Split('/')){
            if(part.Length==0||part is "." or ".."||part.EndsWith('.')||part.EndsWith(' ')||part.IndexOfAny(['<','>','"','|','?','*'])>=0)return false;
        }
        normalized=n;return true;
    }
    internal static bool FolderSafe(string root,string folder){
        try{
            string r=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            string f=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if(!f.StartsWith(r+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
            for(var d=new DirectoryInfo(f);d!=null;d=d.Parent){
                if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                if(string.Equals(Path.TrimEndingDirectorySeparator(d.FullName),r,StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
    }
    internal static bool TryRead(string root,string folder,string name,long offset,int count,out byte[] data,bool preferPartial=false){
        data=[];
        if(offset<0||count<0||count>(4<<20))return false;
        if(!SafeRelative(name,out string n))return false;
        if(!FolderSafe(root,folder))return false;
        string final;
        try{final=Path.GetFullPath(Path.Combine(folder,n.Replace('/','\\')));}catch(Exception ex)when(ex is ArgumentException or NotSupportedException or PathTooLongException){return false;}
        string prefix=Path.TrimEndingDirectorySeparator(folder)+Path.DirectorySeparatorChar;
        if(!final.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return false;
        // While the torrent is incomplete qB writes the "!qB" file; a stale
        // same-named final file must not shadow the verified in-progress data.
        // After completion the final file is preferred and "!qB" is only a
        // fallback for the rename window.
        foreach(string path in preferPartial?new[]{final+".!qB",final}:new[]{final,final+".!qB"}){
            try{
                if(!File.Exists(path))continue;
                var attr=File.GetAttributes(path);
                if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.Device))!=0)continue;
                // ReadWrite/Delete sharing is required: qB must be able to rename
                // the "!qB" file the moment the last piece is verified.
                using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.None);
                if(fs.Length<offset+count)continue;
                fs.Position=offset;
                var buf=new byte[count];int got=0;
                while(got<count){int r=fs.Read(buf,got,count-got);if(r<=0)break;got+=r;}
                if(got==count){data=buf;return true;}
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
        return false;
    }
    internal static string[] Subtitles(string root,string folder,string name){
        try{
            if(!SafeRelative(name,out string n)||!FolderSafe(root,folder))return [];
            string final=Path.GetFullPath(Path.Combine(folder,n.Replace('/','\\')));
            string dir=Path.GetDirectoryName(final)!;
            string stem=Path.GetFileNameWithoutExtension(final);
            var found=new List<string>();
            foreach(string path in Directory.EnumerateFiles(dir,stem+".*",SearchOption.TopDirectoryOnly)){
                string file=Path.GetFileName(path);
                if(!file.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase))continue;
                string suffix=file[stem.Length..];
                if(References.Contains(suffix,StringComparer.OrdinalIgnoreCase))continue;
                if(Path.GetExtension(path).ToLowerInvariant() is not (".ass" or ".srt" or ".ssa" or ".vtt" or ".sub" or ".idx" or ".sup"))continue;
                var attr=File.GetAttributes(path);
                if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)continue;
                found.Add(path);
            }
            return found.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return [];}
    }
}

sealed class StreamSession : IDisposable {
    internal readonly StreamTarget Target;
    internal readonly string Root;
    volatile string folder;
    internal string? Url;
    internal bool Launched,FlagsRestored;
    internal object? WatchOwner;
    internal Process? Player;
    internal StreamPolicy? Policy;
    readonly Func<CancellationToken,Task<StreamBacking?>> refresh;
    readonly SemaphoreSlim refreshing=new(1,1);
    readonly CancellationTokenSource cancel=new();
    readonly int[] allTwo;
    StreamBacking? backing;
    long refreshedAt;
    volatile bool closed;
    int waiting,open;
    long lastActivity=DateTime.UtcNow.Ticks;
    volatile bool playable;
    long required,prefix;
    string kind="",reason="";
    bool indexReady,indexKnown;

    internal StreamSession(StreamTarget target,string root,string folder,Func<CancellationToken,Task<StreamBacking?>> refresh){
        Target=target;Root=root;this.folder=Path.GetFullPath(folder);this.refresh=refresh;
        allTwo=Enumerable.Repeat(2,target.PieceCount).ToArray();
    }
    internal string Hash=>Target.Hash;
    internal string Folder=>folder;
    internal void SetFolder(string value)=>folder=value;
    internal StreamBacking? LatestBacking=>Volatile.Read(ref backing);
    internal bool Closed=>closed;
    internal CancellationToken CancelToken=>cancel.Token;
    internal double Progress=>Volatile.Read(ref backing)?.Progress??0;
    internal string TorrentState=>Volatile.Read(ref backing)?.TorrentState??"";
    internal bool Completed=>Progress>=1;
    internal int Waiting=>Volatile.Read(ref waiting);
    internal int OpenRequests=>Volatile.Read(ref open);
    internal DateTime LastActivityUtc=>new(Interlocked.Read(ref lastActivity),DateTimeKind.Utc);
    internal bool Playable=>playable;
    internal string Container=>kind;
    internal string Reason=>reason;
    internal long RequiredPrefix=>required;
    internal long Prefix=>prefix;
    internal bool IndexReady=>indexReady;
    internal bool IndexKnown=>indexKnown;
    internal string Label()=>StreamProbe.Label(Completed,Playable,Waiting,TorrentState);
    internal void Touch()=>Interlocked.Exchange(ref lastActivity,DateTime.UtcNow.Ticks);
    internal void Close(){if(closed)return;closed=true;try{cancel.Cancel();}catch{}}
    public void Dispose(){Close();cancel.Dispose();refreshing.Dispose();}

    internal async Task<StreamBacking?> RefreshAsync(bool force,CancellationToken ct){
        await refreshing.WaitAsync(ct);
        try{
            long now=Environment.TickCount64;
            if(!force&&backing!=null&&now-refreshedAt<150)return backing;
            StreamBacking? b=await refresh(ct);
            if(b!=null){
                if(b.Progress>=1)b=b with{PieceStates=allTwo};
                else if(b.PieceStates==null||b.PieceStates.Length!=Target.PieceCount||!b.PieceStates.All(v=>v is 0 or 1 or 2))b=b with{PieceStates=[]};
            }
            backing=b;refreshedAt=Environment.TickCount64;
            return b;
        }finally{refreshing.Release();}
    }
    internal async Task<StreamReadiness> EvaluateAsync(CancellationToken ct){
        StreamReadiness r;
        try{
            var b=await RefreshAsync(true,ct);
            if(closed)r=new(false,"",0,0,0,"已停止边看",false,false,true);
            else if(b==null)r=new(false,"",0,0,0,"任务已不可用",false,false,true);
            else r=StreamProbe.Evaluate(Target,b.PieceStates,new StreamView(Root,Folder,Target.Name,b.Progress<1));
        }catch(Exception ex)when(StreamErrors.Transient(ex)&&!ct.IsCancellationRequested){
            r=new(false,"",0,0,0,"等待下载数据",false,false,true);
        }catch(Exception ex)when(ex is not OperationCanceledException){
            // A corrupt container or unexpected probe failure must fail closed
            // (fall back to normal download), not escape and freeze the UI.
            r=new(false,"",0,0,0,"文件容器或任务状态异常，将继续普通下载",false,false,false);
        }
        playable=r.Playable;required=r.Required;prefix=r.Prefix;kind=r.Kind;reason=r.Reason;indexReady=r.IndexReady;indexKnown=r.IndexKnown;
        return r;
    }
    internal async Task WaitRangeAsync(long fileOffset,int count,CancellationToken ct,Func<bool>? gone=null){
        bool counted=false;
        try{
            while(true){
                ct.ThrowIfCancellationRequested();
                if(gone?.Invoke()==true)throw new OperationCanceledException();
                StreamBacking? b=null;
                try{b=await RefreshAsync(false,ct);}catch(Exception ex)when(StreamErrors.Transient(ex)&&!ct.IsCancellationRequested){b=null;}
                if(closed||ct.IsCancellationRequested)throw new OperationCanceledException();
                if(b!=null&&StreamProbe.RangeComplete(Target,b.PieceStates,fileOffset,count)){
                    if(counted){Interlocked.Decrement(ref waiting);counted=false;}
                    return;
                }
                if(!counted){Interlocked.Increment(ref waiting);counted=true;}
                await Task.Delay(200,ct);
            }
        }finally{if(counted)Interlocked.Decrement(ref waiting);}
    }
    static bool ClientGone(Socket socket){
        try{return socket.Poll(0,SelectMode.SelectRead)&&socket.Available==0;}catch{return true;}
    }
    static string Mime(string name)=>Path.GetExtension(name).ToLowerInvariant() switch{
        ".mkv"=>"video/x-matroska",".webm"=>"video/webm",".mp4" or ".m4v"=>"video/mp4",".ts"=>"video/mp2t",_=>"application/octet-stream"};
    internal async Task ServeAsync(NetworkStream net,Socket socket,bool head,bool partial,long start,long end,CancellationToken ct){
        Interlocked.Increment(ref open);Touch();
        try{
            long total=Target.FileSize,len=end-start+1;
            var sb=new StringBuilder();
            sb.Append(partial?"HTTP/1.1 206 Partial Content\r\n":"HTTP/1.1 200 OK\r\n");
            sb.Append("Content-Type: ").Append(Mime(Target.Name)).Append("\r\n");
            sb.Append("Content-Length: ").Append(len).Append("\r\n");
            sb.Append("Accept-Ranges: bytes\r\nCache-Control: no-store\r\nConnection: close\r\n");
            if(partial)sb.Append("Content-Range: bytes ").Append(start).Append('-').Append(end).Append('/').Append(total).Append("\r\n");
            sb.Append("\r\n");
            await net.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()),ct);
            if(head)return;
            long pos=start;int missing=0;
            while(pos<=end){
                ct.ThrowIfCancellationRequested();
                if(ClientGone(socket))return;
                int n=(int)Math.Min(StreamProbe.Chunk,end-pos+1);
                await WaitRangeAsync(pos,n,ct,()=>ClientGone(socket));
                if(!StreamFiles.TryRead(Root,Folder,Target.Name,pos,n,out var data,Progress<1)){
                    // Rename/move windows must not read a hole or a stale file:
                    // wait until the final or "!qB" path is readable again.
                    missing++;
                    if(missing>120)return;
                    await Task.Delay(200,ct);
                    continue;
                }
                missing=0;
                await net.WriteAsync(data,ct);
                pos+=n;Touch();
            }
        }catch(Exception ex)when(ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException or ObjectDisposedException or UnauthorizedAccessException){}
        finally{Interlocked.Decrement(ref open);Touch();}
    }
}

sealed class StreamServer : IDisposable {
    readonly TcpListener listener;
    readonly CancellationTokenSource cancel=new();
    readonly Func<string,StreamSession?> resolve;
    readonly string token;
    internal int Port{get;}
    internal StreamServer(Func<string,StreamSession?> resolve){
        this.resolve=resolve;
        token=Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start(64);
        Port=((IPEndPoint)listener.LocalEndpoint).Port;
        // Run the accept loop off the UI thread: its cancellation during
        // FormClosing must not try to post back to a blocking WinForms context.
        _=Task.Run(AcceptLoop);
    }
    internal string UrlFor(StreamTarget target)=>$"http://127.0.0.1:{Port}/miku/{token}/{target.Hash}/video{Path.GetExtension(target.Name).ToLowerInvariant()}";
    async Task AcceptLoop(){
        while(!cancel.IsCancellationRequested){
            TcpClient client;
            try{client=await listener.AcceptTcpClientAsync(cancel.Token);}
            catch(Exception ex)when(ex is OperationCanceledException or ObjectDisposedException or SocketException){break;}
            _=Handle(client);
        }
    }
    async Task Handle(TcpClient client){
        using(client){
            try{
                client.NoDelay=true;
                Socket socket=client.Client;NetworkStream net=client.GetStream();
                string? head;
                using(var limited=new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,limited.Token))head=await ReadHead(net,linked.Token);
                if(head==null){await Error(net,400,"Bad Request",cancel.Token);return;}
                string[] lines=head.Split("\r\n");
                string[] first=lines[0].Split(' ');
                if(first.Length<3){await Error(net,400,"Bad Request",cancel.Token);return;}
                string method=first[0].ToUpperInvariant(),path=first[1];
                var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                for(int i=1;i<lines.Length;i++){
                    int colon=lines[i].IndexOf(':');
                    if(colon>0)headers[lines[i][..colon].Trim()]=lines[i][(colon+1)..].Trim();
                }
                string prefix="/miku/"+token+"/";
                if(!path.StartsWith(prefix,StringComparison.Ordinal)){await Error(net,404,"Not Found",cancel.Token);return;}
                string rest=path[prefix.Length..];
                int slash=rest.IndexOf('/');
                if(slash<=0||slash==rest.Length-1){await Error(net,404,"Not Found",cancel.Token);return;}
                string hash=rest[..slash].ToLowerInvariant(),file=rest[(slash+1)..];
                if(hash.Length!=40||!hash.All(Uri.IsHexDigit)||file.Length==0||file.Contains('/')||file.Contains('\\')||file.Contains("..")){await Error(net,404,"Not Found",cancel.Token);return;}
                if(method is not ("GET" or "HEAD")){await Error(net,405,"Method Not Allowed",cancel.Token);return;}
                var session=resolve(hash);
                if(session==null||session.Closed){await Error(net,404,"Not Found",cancel.Token);return;}
                long total=session.Target.FileSize;
                bool partial=false;long start=0,end=total-1;
                if(headers.TryGetValue("range",out var range)){
                    var parsed=ParseRange(range,total);
                    if(parsed.Kind==1){await Unsatisfiable(net,total,cancel.Token);return;}
                    if(parsed.Kind==2){partial=true;start=parsed.Start;end=parsed.End;}
                }
                using var both=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,session.CancelToken);
                await session.ServeAsync(net,socket,method=="HEAD",partial,start,end,both.Token);
            }catch(Exception ex)when(ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException or ArgumentException or InvalidOperationException){}
        }
    }
    static async Task<string?> ReadHead(NetworkStream net,CancellationToken ct){
        var buf=new byte[16384];int n=0;
        while(n<buf.Length){
            int take=Math.Min(1024,buf.Length-n);
            int r=await net.ReadAsync(buf.AsMemory(n,take),ct);
            if(r<=0)return null;
            n+=r;
            if(n>=4){
                for(int i=Math.Max(0,n-r-3);i<=n-4;i++){
                    if(buf[i]=='\r'&&buf[i+1]=='\n'&&buf[i+2]=='\r'&&buf[i+3]=='\n')return Encoding.ASCII.GetString(buf,0,i);
                }
            }
        }
        return null;
    }
    // 0 = full, 1 = unsatisfiable, 2 = single range. Unsupported or multi-range
    // forms are ignored per RFC 7233 and answered with the full file.
    internal static (int Kind,long Start,long End) ParseRange(string header,long total){
        if(!header.StartsWith("bytes=",StringComparison.OrdinalIgnoreCase))return (0,0,total-1);
        string spec=header["bytes=".Length..].Trim();
        if(spec.Contains(','))return (0,0,total-1);
        int dash=spec.IndexOf('-');
        if(dash<0)return (0,0,total-1);
        string a=spec[..dash].Trim(),b=spec[(dash+1)..].Trim();
        if(a.Length==0){
            if(b.Length==0||!long.TryParse(b,NumberStyles.None,CultureInfo.InvariantCulture,out long suffix))return (0,0,total-1);
            if(suffix<=0)return (1,0,0);
            return (2,Math.Max(0,total-suffix),total-1);
        }
        if(!long.TryParse(a,NumberStyles.None,CultureInfo.InvariantCulture,out long start))return (0,0,total-1);
        long end=total-1;
        if(b.Length>0&&!long.TryParse(b,NumberStyles.None,CultureInfo.InvariantCulture,out end))return (0,0,total-1);
        if(start<0||start>=total||end<start)return (1,0,0);
        if(end>=total)end=total-1;
        return (2,start,end);
    }
    async Task Error(NetworkStream net,int code,string reason,CancellationToken ct){
        try{
            string body=code+" "+reason+"\n";
            await net.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {reason}\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"),ct);
        }catch{}
    }
    async Task Unsatisfiable(NetworkStream net,long total,CancellationToken ct){
        try{await net.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{total}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"),ct);}catch{}
    }
    public void Dispose(){
        try{cancel.Cancel();}catch{}
        try{listener.Stop();}catch{}
        cancel.Dispose();
    }
}

// Coordinates entry/exit, policy changes and player lifetime. All qB mutations
// go through this gate; HTTP data-plane requests only read the session snapshot.
sealed class StreamCoordinator : IDisposable {
    readonly Downloader qb;
    readonly Func<string> rootOf;
    internal string Root=>rootOf();
    readonly Func<string,string[],Process?> launch;
    readonly Action<string> note;
    readonly ConcurrentDictionary<string,StreamSession> sessions=new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim gate=new(1,1);
    StreamServer? server;
    internal StreamCoordinator(Downloader qb,Func<string> root,Func<string,string[],Process?> launch,Action<string> note){
        this.qb=qb;this.rootOf=root;this.launch=launch;this.note=note;
    }
    internal Action<string,Process?>? OnLaunch;
    internal bool Any=>!sessions.IsEmpty;
    internal bool Has(string hash)=>sessions.ContainsKey(hash);
    internal string? Label(string hash)=>sessions.TryGetValue(hash,out var s)?s.Label():null;
    internal string? UrlForTest(string hash)=>sessions.TryGetValue(hash,out var s)?s.Url:null;
    internal StreamSession? SessionForTest(string hash)=>sessions.GetValueOrDefault(hash);

    internal async Task<StreamStart> Begin(string hash,string folder,bool existingOnly=false,object? watchOwner=null){
        hash=hash.ToLowerInvariant();
        await gate.WaitAsync();
        try{
            if(sessions.TryGetValue(hash,out var existing)){
                if(existing.WatchOwner!=watchOwner)return new(false,"该集正在播放，请先结束原播放。");
                var ready=await existing.EvaluateAsync(CancellationToken.None);
                if(!ready.Supported){await EndCoreAsync(existing,ready.Reason);return new StreamStart(false,ready.Reason);}
                await TryLaunchAsync(existing);
                if(!sessions.ContainsKey(hash))return new StreamStart(false,"播放器启动失败，将继续普通下载，完成后可播放。");
                return new StreamStart(true,existing.Launched?"已开始边下边看":"边下边看 · "+existing.Label());
            }
            if(existingOnly)return new StreamStart(false,"已全部暂停，请先点「继续全部」再边下边看。");
            string root=Path.GetFullPath(Root);
            folder=Path.GetFullPath(folder);
            if(!StreamFiles.FolderSafe(root,folder))return new StreamStart(false,"下载目录不在媒体库内或包含链接，无法边下边看，将继续普通下载。");
            Transfer? t;
            try{t=await qb.Torrent(hash);}
            catch(Exception ex)when(StreamErrors.Transient(ex)){return new StreamStart(false,"暂时无法读取下载任务，请稍后再试。");}
            if(t==null)return new StreamStart(false,"未找到当前下载任务，不能边下边看，将继续普通下载。");
            if(t.progress>=1)return new StreamStart(false,"该集已完成，可直接播放。");
            if(t.state is "stoppedDL" or "pausedDL")return new StreamStart(false,"已暂停，请先在下载列表继续该任务。");
            if(t.state is "metaDL" or "forcedMetaDL")return new StreamStart(false,"任务尚未取得文件信息，请稍后重试。");
            if(t.state is "error" or "missingFiles")return new StreamStart(false,"当前任务异常，无法边下边看，将继续普通下载。");
            if(!Path.TrimEndingDirectorySeparator(Path.GetFullPath(t.save_path)).Equals(Path.TrimEndingDirectorySeparator(folder),StringComparison.OrdinalIgnoreCase))
                return new StreamStart(false,"任务目录与记录不一致，不能边下边看，将继续普通下载。");
            TorrentProperties? props;TorrentFile[] files;int[] states;
            try{
                props=await qb.Properties(hash);
                files=await qb.FilesDetail(hash);
                states=await qb.PieceStates(hash);
            }catch(Exception ex)when(StreamErrors.Transient(ex)){return new StreamStart(false,"无法读取任务文件或分片信息，请稍后重试。");}
            var target=StreamProbe.BuildTarget(hash,props,files,out string error);
            if(target==null)return new StreamStart(false,error);
            if(states.Length!=target.PieceCount||!states.All(v=>v is 0 or 1 or 2))
                return new StreamStart(false,"无法读取任务的分片状态，不能确认可读片段，将继续普通下载。");
            var probe=StreamProbe.Evaluate(target,states,new StreamView(root,folder,target.Name,true));
            if(!probe.Supported)return new StreamStart(false,probe.Reason);
            var policy=new StreamPolicy{SeqOriginal=t.seq_dl,FirstOriginal=t.f_l_piece_prio};
            bool ok=true;
            try{
                if(!t.seq_dl){
                    var changed=await EnsureFlag(hash,true,true);
                    if(changed.Ok){if(changed.Changed)policy.SeqChanged=true;}
                    else ok=false;
                }
                if(ok&&!t.f_l_piece_prio){
                    var changed=await EnsureFlag(hash,false,true);
                    if(changed.Ok){if(changed.Changed)policy.FirstChanged=true;}
                    else ok=false;
                }
            }catch(Exception ex)when(StreamErrors.Transient(ex)){ok=false;}
            if(!ok){
                bool restored=await RestoreFlagsAsync(hash,policy);
                return new StreamStart(false,restored?"无法设置边下边看的下载策略，已保留原设置并继续普通下载。":"无法设置边下边看的下载策略，且未能恢复原设置，请在内置下载器中检查并继续普通下载。");
            }
            StreamSession? session=null;
            try{
                session=new StreamSession(target,root,folder,RefreshFor(hash));
                session.Policy=policy;
                session.WatchOwner=watchOwner;
                server??=new StreamServer(h=>sessions.GetValueOrDefault(h));
                session.Url=server.UrlFor(target);
                sessions[hash]=session;
                var ready=await session.EvaluateAsync(CancellationToken.None);
                if(!ready.Supported){
                    sessions.TryRemove(hash,out _);session.Close();
                    bool rolled=await RestoreFlagsAsync(session);
                    return new StreamStart(false,ready.Reason+(rolled?"":" · 下载策略未恢复，请在内置下载器中检查"));
                }
                await TryLaunchAsync(session);
                if(!sessions.ContainsKey(hash)||session.Closed)
                    return new StreamStart(false,"播放器启动失败，将继续普通下载，完成后可播放。");
                return new StreamStart(true,session.Launched?"已开始边下边看":"边下边看 · "+session.Label());
            }catch(Exception ex)when(StreamErrors.Transient(ex)||ex is SocketException or InvalidOperationException or ObjectDisposedException){
                // Anything failing after the flags were changed must undo this
                // session's own change instead of leaving qB in streaming mode.
                sessions.TryRemove(hash,out _);
                session?.Close();
                bool restored=await RestoreFlagsAsync(hash,policy);
                return new StreamStart(false,restored?"边下边看启动失败，已恢复设置并继续普通下载。":"边下边看启动失败，且未能恢复设置，请在内置下载器中检查并继续普通下载。");
            }
        }finally{gate.Release();}
    }

    Func<CancellationToken,Task<StreamBacking?>> RefreshFor(string hash)=>async ct=>{
        var info=await qb.Torrent(hash);
        if(info==null)return null;
        int[] states;
        try{states=await qb.PieceStates(hash);}
        catch(Exception ex)when(ex is System.Text.Json.JsonException or HttpRequestException){states=[];}
        return new StreamBacking(states,info.state,info.progress,info.seq_dl,info.f_l_piece_prio);
    };

    internal async Task TickAsync(IReadOnlyDictionary<string,Transfer> tasks){
        if(sessions.IsEmpty)return;
        await gate.WaitAsync();
        try{
            foreach(var s in sessions.Values.ToArray()){
                if(s.Closed){sessions.TryRemove(s.Hash,out _);continue;}
                try{
                    Transfer? t=tasks.TryGetValue(s.Hash,out var row)?row:null;
                    if(t==null){
                        if(tasks.Count>0)await EndCoreAsync(s,"任务已不存在，已停止边看");
                        continue;
                    }
                    string newest;
                    try{newest=Path.TrimEndingDirectorySeparator(Path.GetFullPath(t.save_path));}catch(Exception ex)when(ex is ArgumentException or NotSupportedException or PathTooLongException){await EndCoreAsync(s,"任务目录已变化，已停止边看");continue;}
                    if(!newest.Equals(Path.TrimEndingDirectorySeparator(s.Folder),StringComparison.OrdinalIgnoreCase)){
                        // qB may move a task (relocate/category) while it is
                        // still streaming. Follow the folder only when it stays
                        // inside our library and has no link in the path.
                        if(!StreamFiles.FolderSafe(Root,newest)){await EndCoreAsync(s,"任务目录已移出媒体库，已停止边看");continue;}
                        s.SetFolder(newest);
                    }
                    if(t.state is "error" or "missingFiles"){await EndCoreAsync(s,"任务异常，已停止边看");continue;}
                    var readiness=await s.EvaluateAsync(CancellationToken.None);
                    if(s.Policy!=null&&s.LatestBacking is {} latest){
                        // Remember any observed user/other change, even if the
                        // value is toggled back before exit; only an unchanged
                        // setting made by this session is restored.
                        if(s.Policy.SeqChanged&&latest.SeqDl!=s.Policy.SeqApplied)s.Policy.SeqUserTouched=true;
                        if(s.Policy.FirstChanged&&latest.FirstLast!=s.Policy.FirstApplied)s.Policy.FirstUserTouched=true;
                    }
                    if(!readiness.Supported){
                        await EndCoreAsync(s,readiness.Reason);
                        continue;
                    }
                    if(s.Completed&&!s.FlagsRestored){
                        bool restored=await RestoreFlagsAsync(s);
                        if(!restored)note("边下边看已下载完成，但下载策略未能恢复，请在内置下载器中检查");
                        else if(s.Policy is{SeqChanged:true} or{FirstChanged:true})note("边下边看已下载完成，已恢复本次修改的下载策略");
                    }
                    if(!s.Launched)await TryLaunchAsync(s);
                    var now=DateTime.UtcNow;
                    if(s.Launched&&s.Player is{} p){
                        bool exited;try{exited=p.HasExited;}catch{exited=true;}
                        if(exited&&s.OpenRequests==0&&now-s.LastActivityUtc>TimeSpan.FromSeconds(4))await EndCoreAsync(s,"播放器已关闭，已停止边看");
                    }else if(s.Launched&&s.Player==null&&s.OpenRequests==0&&now-s.LastActivityUtc>TimeSpan.FromSeconds(45))
                        await EndCoreAsync(s,"边看已结束");
                }catch(Exception ex)when(StreamErrors.Transient(ex)){/* transient qB/IO errors keep the session waiting */}
                catch(Exception){try{await EndCoreAsync(s,"边看遇到异常，已停止边看并继续普通下载");}catch{}}
            }
        }finally{gate.Release();}
    }

    async Task TryLaunchAsync(StreamSession s){
        if(s.Launched||s.Closed||!s.Playable||s.WatchOwner!=null)return;
        string[] subs;
        try{subs=StreamFiles.Subtitles(Root,s.Folder,s.Target.Name);}catch{subs=[];}
        try{
            var p=launch(s.Url!,subs);
            s.Launched=true;s.Player=p;s.Touch();
            OnLaunch?.Invoke(s.Hash,p);
            note("边下边看 · 已开始播放 · "+Path.GetFileName(s.Target.Name)+(subs.Length>0?" · 已附带 "+subs.Length+" 个同目录字幕":""));
        }catch(Exception){
            await EndCoreAsync(s,"播放器启动失败，已停止边看并继续普通下载");
        }
    }
    internal event Action<string,string>? Ended;
    async Task EndCoreAsync(StreamSession s,string reason){
        sessions.TryRemove(s.Hash,out _);
        s.Close();
        bool needed=s.Policy is{SeqChanged:true} or{FirstChanged:true};
        bool restored=await RestoreFlagsAsync(s);
        string message=reason+(needed&&!restored?" · 下载策略未恢复，请在内置下载器中检查":"");
        note(message);
        Ended?.Invoke(s.Hash,message);
    }
    internal StreamSession? WatchSession(string hash,object owner)=>
        sessions.TryGetValue(hash,out var s)&&s.WatchOwner==owner&&!s.Closed?s:null;
    internal async Task<bool> Leave(string hash,string? message=null,object? watchOwner=null){
        hash=hash.ToLowerInvariant();
        await gate.WaitAsync();
        try{
            if(watchOwner!=null&&WatchSession(hash,watchOwner)==null)return false;
            if(!sessions.TryRemove(hash,out var s))return false;
            s.Close();
            bool needed=s.Policy is{SeqChanged:true} or{FirstChanged:true};
            bool restored=await RestoreFlagsAsync(s);
            note((message??"已停止边看")+(needed&&!restored?" · 下载策略未恢复，请在内置下载器中检查":""));
            return true;
        }finally{gate.Release();}
    }
    internal async Task ShutdownAsync(){
        bool got=false;
        try{got=await gate.WaitAsync(TimeSpan.FromSeconds(3));}catch{}
        if(!got){
            note("退出时边看会话忙，下载策略可能未恢复，请在内置下载器中检查");
            return;
        }
        try{
            foreach(var s in sessions.Values.ToArray()){
                sessions.TryRemove(s.Hash,out _);s.Close();
                bool restored=true;
                try{restored=await RestoreFlagsAsync(s);}catch{restored=false;}
                if(!restored)note("边看已结束 · 下载策略未恢复，请在内置下载器中检查");
            }
            server?.Dispose();server=null;
        }finally{gate.Release();}
    }
    public void Dispose(){
        foreach(var s in sessions.Values.ToArray())s.Close();
        server?.Dispose();server=null;
    }

    async Task<bool> RestoreFlagsAsync(StreamSession s){
        if(s.FlagsRestored)return true;
        if(s.Policy==null){s.FlagsRestored=true;return true;}
        bool ok=await RestoreFlagsAsync(s.Hash,s.Policy);
        s.FlagsRestored=true;
        return ok;
    }
    async Task<bool> RestoreFlagsAsync(string hash,StreamPolicy p){
        if(!p.SeqChanged&&!p.FirstChanged)return true;
        Transfer? t;
        try{t=await qb.Torrent(hash);}catch(Exception ex)when(StreamErrors.Transient(ex)){return false;}
        if(t==null)return true;
        bool ok=true;
        try{
            if(p.SeqChanged&&!p.SeqUserTouched&&t.seq_dl==p.SeqApplied&&t.seq_dl!=p.SeqOriginal&&!(await EnsureFlag(hash,true,p.SeqOriginal)).Ok)ok=false;
            if(ok&&p.FirstChanged&&!p.FirstUserTouched&&t.f_l_piece_prio==p.FirstApplied&&t.f_l_piece_prio!=p.FirstOriginal&&!(await EnsureFlag(hash,false,p.FirstOriginal)).Ok)ok=false;
        }catch(Exception ex)when(StreamErrors.Transient(ex)){ok=false;}
        return ok;
    }
    // Toggle endpoints are non-idempotent. Read first, toggle at most once per
    // reported mismatch, then poll the read-back. A transport failure is never
    // replayed: the read-back alone decides whether the change actually stuck.
    async Task<(bool Ok,bool Changed)> EnsureFlag(string hash,bool seq,bool value){
        bool issued=false;
        for(int attempt=0;attempt<2;attempt++){
            bool beforeMatch=false;
            try{beforeMatch=await FlagIs(hash,seq,value,1);}catch(Exception ex)when(StreamErrors.Transient(ex)){return(false,issued);}
            if(beforeMatch)return(true,issued);
            Transfer? before=null;
            try{before=await qb.Torrent(hash);}catch(Exception ex)when(StreamErrors.Transient(ex)){return(false,issued);}
            if(before==null)return(false,issued);
            bool was=seq?before.seq_dl:before.f_l_piece_prio;
            if(was==value)return(true,issued);
            bool threw=false;
            issued=true;
            try{if(seq)await qb.ToggleSequential(hash);else await qb.ToggleFirstLast(hash);}
            catch(Exception ex)when(StreamErrors.Transient(ex)){threw=true;}
            bool match=false;
            try{match=await FlagIs(hash,seq,value,10);}catch(Exception ex)when(StreamErrors.Transient(ex)){match=false;}
            if(match)return(true,issued);
            if(threw)return(false,issued);
            Transfer? after=null;
            try{after=await qb.Torrent(hash);}catch(Exception ex)when(StreamErrors.Transient(ex)){return(false,issued);}
            if(after==null)return(false,issued);
            bool now=seq?after.seq_dl:after.f_l_piece_prio;
            if(now==was)continue; // toggle had no observed effect: one bounded retry
            return(false,issued);  // unexpected value: do not toggle again
        }
        return(false,issued);
    }
    async Task<bool> FlagIs(string hash,bool seq,bool value,int polls){
        for(int i=0;i<polls;i++){
            Transfer? t=null;
            try{t=await qb.Torrent(hash);}catch(Exception ex)when(StreamErrors.Transient(ex)){return false;}
            if(t==null)return false;
            if((seq?t.seq_dl:t.f_l_piece_prio)==value)return true;
            if(i+1<polls)await Task.Delay(100);
        }
        return false;
    }
}
