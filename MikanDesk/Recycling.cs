using System.Runtime.InteropServices;

static class Recycling {
    static string Library=>Host.Root;
    const string Suffix=".!qB";
    static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;

    public static void Validate(string folder,IEnumerable<string> relativeFiles)=>
        ValidateUnder(Library,folder,relativeFiles);

    static void Require(bool allowed,string reason){
        if(!allowed)throw new InvalidDataException("取消清理，"+reason+"。");
    }
    static void Component(string name){
        Require(!string.IsNullOrWhiteSpace(name)&&name.Length<=255&&name[^1] is not (' ' or '.')&&
                name.IndexOfAny(Path.GetInvalidFileNameChars())<0 && !name.Contains(".{",StringComparison.Ordinal),
            "目录或文件名不安全");
        string stem=name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        Require(stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CLOCK$" or "CONIN$" or "CONOUT$")
            && !(stem.Length==4&&stem[..3] is "COM" or "LPT"&&"0123456789¹²³".Contains(stem[3])),
            "目录或文件名包含设备名称");
    }
    static void PlainDirectory(string dir){
        FileAttributes attrs=File.GetAttributes(dir);
        Require((attrs&(FileAttributes.ReparsePoint|FileAttributes.Directory))==FileAttributes.Directory,
            "仅支持普通目录，不能处理链接或挂载点");
    }

    // Testable independently of the shell. Only Send may initiate a recycle operation,
    // and its library root cannot be overridden.
    internal static string ValidateUnder(string root,string folder,IEnumerable<string> relativeFiles){
        var candidate=VerifiedFolder(root,folder);
        return ValidateContents(candidate,relativeFiles);
    }
    static string VerifiedFolder(string root,string folder){
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Require(!string.IsNullOrWhiteSpace(folder)&&Path.IsPathFullyQualified(folder),"需要完整的番剧目录路径");
        var candidate=Path.TrimEndingDirectorySeparator(folder.Replace('/','\\'));
        Require(Paths.Equals(Path.GetDirectoryName(candidate),root)&&Paths.Equals(candidate,Path.GetFullPath(candidate)),
            "只允许清理番剧库的直接子目录");
        Component(Path.GetFileName(candidate));
        PlainDirectory(root);
        PlainDirectory(candidate);
        // Resolve the on-disk long name, rejecting 8.3 aliases and ambiguous case matches.
        var exact=Directory.EnumerateDirectories(root).Where(path=>Paths.Equals(path,candidate)).Take(2).ToArray();
        Require(exact.Length==1,"未能唯一定位番剧目录");
        return exact[0];
    }

    // A series folder often contains many episodes. Resolve only names in the
    // torrent manifest and never pass the parent folder to the shell here.
    internal static string[] EpisodeFiles(string root,string folder,IEnumerable<string> files,IEnumerable<string> protectedNames){
        var dir=VerifiedFolder(root,folder);
        var excluded=protectedNames.Select(n=>n.Replace('/','\\')).ToHashSet(Paths);
        var result=new HashSet<string>(Paths);
        foreach(string entry in files){
            Require(!string.IsNullOrWhiteSpace(entry)&&entry.Length<=1024&&!Path.IsPathRooted(entry),"路径无效");
            var parts=entry.Replace('/','\\').Split('\\');
            Require(parts.Length<=32&&!entry.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase),"文件名无效");
            foreach(var part in parts)Component(part);
            string rel=string.Join('\\',parts);
            if(excluded.Contains(rel)||excluded.Contains(rel+Suffix))continue;
            string parent=dir;
            for(int i=0;i<parts.Length;i++){
                bool leaf=i==parts.Length-1;
                var matches=Directory.EnumerateFileSystemEntries(parent).Where(p=>
                    Paths.Equals(Path.GetFileName(p),parts[i])||leaf&&Paths.Equals(Path.GetFileName(p),parts[i]+Suffix)).Take(2).ToArray();
                if(matches.Length==0)break;
                Require(matches.Length==1,"同名文件冲突");
                parent=matches[0];
                if(leaf){
                    Require((File.GetAttributes(parent)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0,"文件不是普通文件");
                    result.Add(parent);
                }else PlainDirectory(parent);
            }
        }
        return result.ToArray();
    }

    // Returns the files that were actually moved so callers can verify each
    // removed record against its own manifest instead of treating one moved
    // file as proof that every record in the batch was recycled.
    public static string[] SendEpisode(string folder,string[] files,string[] excluded){
        string[] Find()=>EpisodeFiles(Library,folder,files,excluded);
        var targets=Find();
        if(targets.Length==0)return targets;
        MoveToBin(targets,()=>Require(Find().ToHashSet(Paths).SetEquals(targets),"文件清单已变化"));
        return targets;
    }

    static string ValidateContents(string candidate,IEnumerable<string> relativeFiles){
        var allowedFiles=new HashSet<string>(Paths);
        var allowedDirs=new HashSet<string>(Paths);
        foreach(string entry in relativeFiles){
            Require(!string.IsNullOrWhiteSpace(entry)&&entry.Length<=1024&&!Path.IsPathRooted(entry),"任务文件清单包含非法路径");
            var parts=entry.Replace('/','\\').Split('\\');
            Require(parts.Length<=32,"任务目录层级过多");
            string sub="";
            for(int i=0;i<parts.Length;i++){
                Component(parts[i]);
                sub=Path.Combine(sub,parts[i]);
                if(i<parts.Length-1)allowedDirs.Add(sub);
            }
            Require(!sub.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase),"请传入任务的原始文件名");
            allowedFiles.Add(sub);
        }
        Require(!allowedDirs.Overlaps(allowedFiles),"文件与目录清单冲突");
        var seen=new HashSet<string>(Paths);
        void Verify(string dir){
            PlainDirectory(dir);
            foreach(string path in Directory.EnumerateFileSystemEntries(dir)){
                string rel=Path.GetRelativePath(candidate,path);
                var attrs=File.GetAttributes(path);
                Require((attrs&FileAttributes.ReparsePoint)==0,"目录中有链接或挂载点");
                if((attrs&FileAttributes.Directory)!=0){
                    Require(allowedDirs.Contains(rel)&&seen.Add(rel),"含有未列入下载任务的目录");
                    Verify(path);
                }else{
                    string original=rel.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase)?rel[..^Suffix.Length]:rel;
                    Require(allowedFiles.Contains(original)&&seen.Add(original),"有额外文件，或同名文件和未完成文件同时存在");
                }
            }
        }
        Verify(candidate);
        return candidate;
    }

    const uint FOF_ALLOWUNDO=0x40, FOF_NO_CONNECTED_ELEMENTS=0x2000, FOF_WANTNUKEWARNING=0x4000;
    const uint FOFX_RECYCLEONDELETE=0x00080000, FOFX_ADDUNDORECORD=0x20000000;
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid riid,out IntPtr item);

    // IFileOperation vtable order in shobjidl_core.h. Unused slots are never invoked.
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation{
        void Advise();void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage();void SetProgressDialog();void SetProperties();void SetOwnerWindow();
        void ApplyPropertiesToItem();void ApplyPropertiesToItems();
        void RenameItem();void RenameItems();void MoveItem();void MoveItems();void CopyItem();void CopyItems();
        void DeleteItem(IntPtr item,IntPtr progress);
        void DeleteItems();void NewItem();
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }

    public static void Send(string folder,IEnumerable<string> relativeFiles){
        var files=relativeFiles.ToArray();
        var target=ValidateUnder(Library,folder,files);
        MoveToBin([target],()=>Validate(target,files));
    }
    static void MoveToBin(string[] targets,Action verify){
        if(!OperatingSystem.IsWindowsVersionAtLeast(6,2)||Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)
            throw new InvalidOperationException("请在 Windows 的桌面线程中操作回收站。");
        var clsid=new Guid("3AD05575-8857-4850-9277-11B85BDB8E09");
        var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid,true)!)!;
        try{
            // Never request silent or yes-to-all handling, and never fall back to deleting files.
            op.SetOperationFlags(FOFX_RECYCLEONDELETE|FOF_WANTNUKEWARNING|FOF_NO_CONNECTED_ELEMENTS|FOF_ALLOWUNDO|FOFX_ADDUNDORECORD);
            foreach(var target in targets){
                SHCreateItemFromParsingName(target,IntPtr.Zero,ref iid,out var item);
                try{op.DeleteItem(item,IntPtr.Zero);}
                finally{Marshal.Release(item);}
            }
            verify();
            op.PerformOperations();
            op.GetAnyOperationsAborted(out bool aborted);
            if(aborted)throw new OperationCanceledException("已取消移动到回收站。");
            foreach(var target in targets){
                try{_=File.GetAttributes(target);}
                catch(FileNotFoundException){continue;}
                catch(DirectoryNotFoundException){PlainDirectory(Library);continue;}
                throw new IOException("仍有文件未回收。");
            }
        }catch(COMException ex)when(ex.HResult is unchecked((int)0x800704C7) or unchecked((int)0x80004004)){
            throw new OperationCanceledException("已取消移动到回收站。",ex);
        }finally{
            Marshal.ReleaseComObject(op);
        }
    }
}
