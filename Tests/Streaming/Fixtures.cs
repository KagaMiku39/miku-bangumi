using System.Buffers.Binary;
using System.Text;

// Synthetic container headers for the streaming probe. They are deliberately
// tiny and deterministic: the probe only walks EBML/ISO-BMFF/TS structure, it
// never decodes media. No real or user media is involved.
static class Fixtures {
    internal static byte[] Pattern(int size){
        var b=new byte[size];
        for(int i=0;i<size;i++)b[i]=(byte)((i*31+7)&0xff);
        return b;
    }
    static byte[] IdBytes(uint id){
        if(id<=0xFF)return[(byte)id];
        if(id<=0xFFFF)return[(byte)(id>>8),(byte)id];
        if(id<=0xFFFFFF)return[(byte)(id>>16),(byte)(id>>8),(byte)id];
        return[(byte)(id>>24),(byte)(id>>16),(byte)(id>>8),(byte)id];
    }
    static byte[] SizeVint(long v){
        for(int n=1;n<=8;n++){
            long max=(1L<<(7*n))-1;
            if(v<=max-1){
                var b=new byte[n];
                long x=v;
                for(int i=n-1;i>=0;i--){b[i]=(byte)(x&0xff);x>>=8;}
                b[0]|=(byte)(0x80>>(n-1));
                return b;
            }
        }
        throw new ArgumentOutOfRangeException(nameof(v));
    }
    static byte[] Concat(params byte[][] parts){
        int n=0;foreach(var p in parts)n+=p.Length;
        var r=new byte[n];int at=0;
        foreach(var p in parts){Buffer.BlockCopy(p,0,r,at,p.Length);at+=p.Length;}
        return r;
    }
    static byte[] Element(uint id,byte[] payload)=>Concat(IdBytes(id),SizeVint(payload.Length),payload);
    static byte[] UInt(long value,int width=0){
        if(width==0){width=1;while(width<8&&value>=(1L<<(8*width)))width++;}
        var b=new byte[width];
        for(int i=width-1;i>=0;i--){b[i]=(byte)(value&0xff);value>>=8;}
        return b;
    }
    static byte[] DoubleBE(double v){
        var b=new byte[8];BinaryPrimitives.WriteUInt64BigEndian(b,(ulong)BitConverter.DoubleToInt64Bits(v));return b;
    }
    static byte[] Ascii(string s)=>Encoding.ASCII.GetBytes(s);
    static byte[] BoxHeader(string type,long size){
        var b=new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(0,4),(uint)size);
        Encoding.ASCII.GetBytes(type).CopyTo(b,4);
        return b;
    }
    static byte[] Box(string type,byte[] payload)=>Concat(BoxHeader(type,payload.Length+8),payload);
    static byte[] Mvhd(uint timescale,uint duration){
        var p=new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(12,4),timescale);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(16,4),duration);
        return Box("mvhd",p);
    }
    // 8 MiB synthetic MKV with a 24 s duration: header, Info, Tracks and one
    // Cluster at the front; optional SeekHead pointing at a Cues element placed
    // at the very end (the common muxer layout).
    internal static byte[] Mkv(int total,int pieceSize,bool withCues=false,string doc="matroska",bool video=true){
        var ebml=Element(0x1A45DFA3,Concat(
            Element(0x4286,[1]),
            Element(0x4282,Ascii(doc)),
            Element(0x4287,[4])));
        var info=Element(0x1549A966,Concat(
            Element(0x2AD7B1,UInt(1000000,3)),
            Element(0x4489,DoubleBE(24000))));
        var entry=Element(0xAE,Concat(
            Element(0xD7,[1]),
            Element(0x83,[video?(byte)1:(byte)2]),
            Element(0x86,Ascii(video?"V_MPEG4/ISO/AVC":"A_AAC"))));
        var tracks=Element(0x1654AE6B,entry);
        var cluster=Element(0x1F43B675,Concat(Element(0xE7,[0]),Element(0xA3,[0x81,0,0,0,0,0x80,0xAA,0xBB])));
        var segHead=Concat(IdBytes(0x18538067),new byte[]{0x01,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF});
        var data=Pattern(total);
        int p=0;
        static void Put(byte[] target,int offset,byte[] bytes)=>Buffer.BlockCopy(bytes,0,target,offset,bytes.Length);
        Put(data,p,ebml);p+=ebml.Length;
        Put(data,p,segHead);p+=segHead.Length;
        int segStart=p;
        if(withCues){
            var cues=Element(0x1C53BB6B,[1,2,3,4]);
            int cuesPos=total-cues.Length;
            var seek=Element(0x4DBB,Concat(
                Element(0x53AB,IdBytes(0x1C53BB6B)),
                Element(0x53AC,UInt(cuesPos-segStart,4))));
            var seekHead=Element(0x114D9B74,seek);
            Put(data,p,seekHead);p+=seekHead.Length;
            Put(data,p,info);p+=info.Length;
            Put(data,p,tracks);p+=tracks.Length;
            Put(data,p,cluster);p+=cluster.Length;
            Put(data,cuesPos,cues);
        }else{
            Put(data,p,info);p+=info.Length;
            Put(data,p,tracks);p+=tracks.Length;
            Put(data,p,cluster);p+=cluster.Length;
        }
        return data;
    }
    // 8 MiB synthetic MP4 with 24 s duration; moov either right after ftyp or
    // at the very end after mdat.
    internal static byte[] Mp4(int total,int pieceSize,bool moovAtEnd=false){
        var ftyp=Box("ftyp",Concat(Ascii("isom"),new byte[]{0,0,0,0},Ascii("isomiso2avc1mp41")));
        var moov=Box("moov",Mvhd(1000,24000));
        var data=Pattern(total);
        void Put(int offset,byte[] bytes)=>Buffer.BlockCopy(bytes,0,data,offset,bytes.Length);
        if(!moovAtEnd){
            Put(0,ftyp);
            Put(ftyp.Length,moov);
            long mdatStart=ftyp.Length+moov.Length;
            Put((int)mdatStart,BoxHeader("mdat",total-mdatStart));
        }else{
            Put(0,ftyp);
            long mdatStart=ftyp.Length;
            long moovStart=total-moov.Length;
            Put((int)mdatStart,BoxHeader("mdat",moovStart-mdatStart));
            Put((int)moovStart,moov);
        }
        return data;
    }
    internal static byte[] Ts(int total){
        var b=Pattern(total);
        for(int i=0;i*188<total;i++)b[i*188]=0x47;
        return b;
    }
    internal static int[] States(int pieces,params int[] complete){
        var s=new int[pieces];
        foreach(int i in complete)if(i>=0&&i<pieces)s[i]=2;
        return s;
    }
}
