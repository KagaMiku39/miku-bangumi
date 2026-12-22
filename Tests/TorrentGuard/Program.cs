using System.Security.Cryptography;
using System.Text;
if(args is ["--cache",var folder]){
    int pass=0,fail=0;
    foreach(string file in Directory.EnumerateFiles(folder,"*.torrent")){
        try{
            var metadata=File.ReadAllBytes(file);
            TorrentGuard.Validate(metadata,Path.GetFileNameWithoutExtension(file));
            pass++;
        }catch(InvalidDataException ex){fail++;Console.WriteLine($"Rejected {fail}: "+ex.Message);}
    }
    Console.WriteLine($"Local cache check: {pass} passed, {fail} rejected");
    Environment.ExitCode=fail==0?0:1;
    return;
}

int accepted=0,rejected=0;
byte[] B(string s)=>Encoding.UTF8.GetBytes(s);
string S(string text)=>Encoding.UTF8.GetByteCount(text)+":"+text;
string Dict(params (string Key,string Value)[] items)=>"d"+string.Concat(items.OrderBy(e=>e.Key,StringComparer.Ordinal).Select(e=>S(e.Key)+e.Value))+"e";
string L(params string[] values)=>"l"+string.Concat(values)+"e";
string PathList(params string[] names)=>L(names.Select(S).ToArray());
string Row(long size, params string[] names)=>Dict(("length",$"i{size}e"),("path",PathList(names)));
string Single(string name,string length="i20e",string extra="",int pieces=20)=>"d"+S("length")+length+S("name")+S(name)+S("piece length")+"i1024e"+S("pieces")+S(new string('x',pieces))+extra+"e";
string Multi(string root, params string[] rows)=>Dict(("files",L(rows)),("name",S(root)),("piece length","i1024e"),("pieces",S(new string('x',20))));
string Hash(byte[] info)=>Convert.ToHexStringLower(SHA1.HashData(info));
byte[] Wrap(byte[] info)=>[..B("d4:info"),..info,(byte)'e'];
void Check(bool pass,string label){if(!pass)throw new Exception(label);}
void RejectRaw(byte[] data,string hash,string label){
    try{TorrentGuard.Validate(data,hash);}
    catch(InvalidDataException){rejected++;return;}
    throw new Exception("Should reject "+label);
}
void Reject(string info,string label)=>RejectRaw(Wrap(B(info)),Hash(B(info)),label);
void Accept(string info,string[] paths,long bytes=20,bool test=false){
    var (size,files)=TorrentGuard.Inspect(Wrap(B(info)),Hash(B(info)).ToUpperInvariant(),test);
    Check(size==bytes,"size");Check(files.SequenceEqual(paths),"filenames");accepted++;
}
var fonts=Multi("show",Row(10,"main.mkv"),Row(5,"[Group][Fonts].zip"));
Reject(fonts,"regular add cannot include a font archive");
Check(TorrentGuard.Inspect(Wrap(B(fonts)),Hash(B(fonts)),selective:true).Files.Count(TorrentGuard.FontArchive)==1,"selective metadata sees font archive");
foreach(var bad in new[]{"other.zip","[Fonts].zip.exe","[Fonts].rar"}){
    var bytes=B(Multi("show",Row(10,"main.mkv"),Row(5,bad)));
    try{TorrentGuard.Inspect(Wrap(bytes),Hash(bytes),selective:true);throw new Exception("unsafe archive accepted");}
    catch(InvalidDataException){rejected++;}
}
Accept(Single("第01話 [简繁日].mkv"),["第01話 [简繁日].mkv"]);
Accept(Single("公开测试.iso"),["公开测试.iso"],test:true);
Accept(Multi("[Group] E.01 [1080p]",Row(10,"影片.MP4"),Row(5,"字幕","简体.ass"),Row(5,"Fonts.v2","书体.otf")),
    ["[Group] E.01 [1080p]/影片.MP4","[Group] E.01 [1080p]/字幕/简体.ass","[Group] E.01 [1080p]/Fonts.v2/书体.otf"]);
Accept(Single("legacy.mkv",extra:S("name.utf-8")+S("原名.mkv")),["原名.mkv"]);
Accept(Multi("show",Dict(("length","i20e"),("path",PathList("ascii.mp4")),("path.utf-8",PathList("中文.mp4")))),["show/中文.mp4"]);
var gb=CodePagesEncodingProvider.Instance.GetEncoding(936)!.GetBytes("中文.mkv");
byte[] old=[..B("d6:lengthi20e4:name"+gb.Length+":"),..gb,..B("12:piece lengthi1024e6:pieces20:"+new string('a',20)+"e")];
byte[] legacy=[..B("d8:encoding3:GBK4:info"),..old,(byte)'e'];
Check(TorrentGuard.Inspect(legacy,Hash(old)).Files.Single()=="中文.mkv","legacy Chinese");accepted++;
var pad=Dict(("attr",S("p")),("length","i5e"),("path",PathList(".pad","5")));
Accept(Multi("show",Row(10,"main.mkv"),pad,pad),["show/main.mkv"]);
string Tree(string name)=>S("file tree")+Dict((name,Dict(("",Dict(("length","i20e"))))))+S("meta version")+"i2e";
Accept(Single("video.mp4",extra:Tree("video.mp4")),["video.mp4"]);
Reject(Single("video.mp4",extra:Tree("other.mp4")),"hybrid mismatch");
Reject(Single("video.mp4",extra:Tree("bad.exe")),"hybrid non-media");
RejectRaw(legacy,new string('f',40),"wrong hash");
RejectRaw(Wrap(B(Single("foo.mp4"))),"bad","wrong id length");
Reject(Single("公开测试.iso"),"non-test ISO");
foreach(var value in new[]{"aux.mp4","..","../x.mkv","..\\x.mkv","X:stream.mkv","file.mp4.exe","prn.mkv","CoM1.mp4","NUL .MP4","LPT².txt","video.mkv.","video.mkv ","vid\u202Etxt.mkv","d\0.mkv","/root/file.mkv","file.lnk","CONIN$.txt","sub.ass","A.csv","video.mp4.cmd",""})Reject(Single(value),"unsafe name or no video");
foreach(var segment in new[]{"..",".","a/b","a\\b","NUL","C:","LPT1","name ","dot.",""})Reject(Multi("series",Row(10,segment,"main.mkv")),"unsafe directory");
Reject(Multi("spoof.mp4",Row(5,"readme.txt")),"directory must not count as video");
Reject(Multi("series",Row(0,"main.mp4"),Row(10,"note.txt")),"empty video");
Reject(Multi("series",Row(1,"movie.mkv"),Row(2,"MOVIE.MKV")),"case collision");
Reject(Multi("series",Row(1,"clip.mkv"),Row(2,"clip.mkv","foo.ass")),"file-directory collision");
Reject(Multi("series",Row(2,"clip.mkv","foo.ass"),Row(1,"clip.mkv")),"reverse file-directory collision");
Reject(Multi("series",Row(1,"movie.mkv"),Row(2,"payload.exe")),"extra executable");
Reject(Multi("series",Row(1,"movie.mkv"),Row(2,"payload")),"extra unmarked file");
Reject(Multi("series",Dict(("length","i20e"),("path",PathList("a.mkv")),("path.utf-8",PathList("bad.lnk")))),"unsafe alternate name");
Reject(Single("abc.mp4",extra:S("name.utf-8")+S("bad.bat")),"unsafe alternate root");
Reject(Single("abc.mp4",extra:S("attr")+S("l")),"link flag");
Reject(Single("abc.mp4",extra:S("symlink path")+PathList("another.mp4")),"link path");
Reject(Single("abc.mp4",extra:S("name")+S("duplicate.mp4")),"duplicate name");
Reject(Single("abc.mp4",extra:S("files")+L(Row(11,"abc.mp4"))),"conflicting single and multi");
Reject(Single("abc.mp4",pieces:3),"piece length");
foreach(var s in new[]{"i-1e","i-0e","i00e","i+4e","i9999999999999999999999e","i17179869185e","i0e","i123","ie","1000000000000000:x"})Reject(Single("v.mp4",s),"bad length");
Reject(Multi("series",Row(1,"abc.mp4"),Row(long.MaxValue,"sub.srt")),"size overflow");
Reject(Multi("series",Enumerable.Repeat(Row(1,"abc.mp4"),1025).ToArray()),"too many files");
Reject(Single("a.mkv",extra:S("deep")+new string('l',25)+new string('e',25)),"too deep");
Reject(Single("a.mkv",extra:S("excess")+L(Enumerable.Repeat("0:",32001).ToArray())),"too many items");
RejectRaw(new byte[6291457],new string('a',40),"oversized metadata");
var validInfo=B(Single("video.mp4"));
var valid=Wrap(validInfo);
var expected=Hash(validInfo);
RejectRaw([..valid,(byte)'e'],expected,"trailing data");
RejectRaw([..valid[..^1],..B("4:info"),..validInfo,(byte)'e'],expected,"duplicate info");
for(int i=0;i<valid.Length;i++)RejectRaw(valid[..i],expected,"truncated");
var malformed=B(Single("a.mkv"));malformed[Array.IndexOf(malformed,(byte)'.')-1]=255;
RejectRaw(Wrap(malformed),Hash(malformed),"bad UTF-8");
Console.WriteLine($"TorrentGuard: {accepted} expected accepts, {rejected} expected rejects, all passed");
