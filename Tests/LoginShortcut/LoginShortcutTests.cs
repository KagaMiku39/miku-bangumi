using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

sealed record LinkInfo(string TargetPath,string Arguments,string WorkingDirectory);

static class LoginShortcutTests
{
    static int passed,failed;
    static void Check(bool ok,string name){
        if(ok){passed++;Console.WriteLine("ok "+name);}
        else{failed++;Console.WriteLine("FAIL "+name);}
    }
    static Exception? Capture(Action action){
        try{action();return null;}
        catch(Exception ex){return ex;}
    }
    static void Quiet(string name,Action action)=>Check(Capture(action)==null,name);

    static object Shell()=>Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")??throw new InvalidOperationException("WScript.Shell unavailable"))!;
    static object Shortcut(object shell,string path)=>shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path})!;
    static string Prop(object shortcut,string name)=>Convert.ToString(shortcut.GetType().InvokeMember(name,BindingFlags.GetProperty,null,shortcut,null))??"";
    static void Prop(object shortcut,string name,string value)=>shortcut.GetType().InvokeMember(name,BindingFlags.SetProperty,null,shortcut,new object[]{value});
    static void Release(object? o){if(o!=null)try{if(Marshal.IsComObject(o))Marshal.FinalReleaseComObject(o);}catch{}}
    static LinkInfo ReadLink(string path){
        object? shell=null,shortcut=null;
        try{
            shell=Shell();shortcut=Shortcut(shell,path);
            return new LinkInfo(Prop(shortcut,"TargetPath"),Prop(shortcut,"Arguments"),Prop(shortcut,"WorkingDirectory"));
        }finally{Release(shortcut);Release(shell);}
    }
    static void WriteForeignShortcut(string path,string target,string args,string workdir){
        object? shell=null,shortcut=null;
        try{
            shell=Shell();shortcut=Shortcut(shell,path);
            Prop(shortcut,"TargetPath",target);Prop(shortcut,"Arguments",args);Prop(shortcut,"WorkingDirectory",workdir);
            shortcut.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,shortcut,null);
        }finally{Release(shortcut);Release(shell);}
    }
    static (int code,string output,string error) RunCmd(params string[] args){
        var psi=new ProcessStartInfo("cmd.exe"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        psi.ArgumentList.Add("/d");psi.ArgumentList.Add("/c");foreach(var a in args)psi.ArgumentList.Add(a);
        using var p=Process.Start(psi)??throw new InvalidOperationException("cmd start failed");
        string o=p.StandardOutput.ReadToEnd(),e=p.StandardError.ReadToEnd();p.WaitForExit();return(p.ExitCode,o,e);
    }
    static bool CreateJunction(string link,string target){
        if(Directory.Exists(link)||File.Exists(link))return false;
        var r=RunCmd("mklink","/J",link,target);
        if(r.code!=0)Console.WriteLine("junction creation output: "+r.output.Trim()+" "+r.error.Trim());
        return Directory.Exists(link)&&(File.GetAttributes(link)&FileAttributes.ReparsePoint)!=0;
    }
    static void RemoveReparseOrEmptyDir(string path){
        try{if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)Directory.Delete(path,false);}catch{}
    }
    static void SafeDeleteTree(string dir){
        if(!Directory.Exists(dir))return;
        try{
            var attrs=File.GetAttributes(dir);
            if((attrs&FileAttributes.ReparsePoint)!=0){RemoveReparseOrEmptyDir(dir);return;}
            foreach(var f in Directory.GetFiles(dir))try{File.Delete(f);}catch{}
            foreach(var d in Directory.GetDirectories(dir))SafeDeleteTree(d);
            foreach(var d in Directory.GetDirectories(dir))RemoveReparseOrEmptyDir(d);
            Directory.Delete(dir,false);
        }catch{}
    }
    static bool Mentions(Exception? ex,string text)=>ex is InvalidOperationException&&ex.Message.Contains(text,StringComparison.Ordinal);

    static int Main(){
        string root=Path.Combine(Path.GetTempPath(),"Miku-LoginShortcut-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{Run(root);}
        catch(Exception ex){failed++;Console.WriteLine("FAIL unexpected harness exception: "+ex.GetType().Name+": "+ex.Message);}
        finally{SafeDeleteTree(root);}
        Check(!Directory.Exists(root),"temporary test directory cleaned");
        Console.WriteLine($"LoginShortcut tests: {passed} passed, {failed} failed");
        return failed==0?0:1;
    }

    static void Run(string root){
        string startup=Path.Combine(root,"Startup");
        string link=Path.Combine(startup,LoginShortcut.ShortcutFileName);
        string app=Path.Combine(root,"app");
        Directory.CreateDirectory(app);
        string target=Path.GetFullPath(Path.Combine(app,"MikuBangumi.exe"));
        File.WriteAllText(target,"fake exe for shortcut tests only");

        Check(!LoginShortcut.Enabled(startup,target),"empty/missing startup folder is not enabled");
        Quiet("disable when absent is a harmless no-op",()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(!File.Exists(link)&&!Directory.Exists(startup),"disable when absent does not create folders or files");

        Quiet("enable creates shortcut",()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(File.Exists(link)&&(File.GetAttributes(link)&FileAttributes.ReparsePoint)==0,"created shortcut is a normal file, not a reparse point");
        Check(LoginShortcut.Enabled(startup,target),"Enabled returns true for generated shortcut");
        var info=ReadLink(link);
        Check(string.Equals(Path.GetFullPath(info.TargetPath),target,StringComparison.OrdinalIgnoreCase),"shortcut targets requested exe");
        Check(info.Arguments=="--tray","shortcut arguments are exactly --tray");
        Check(string.Equals(Path.GetFullPath(info.WorkingDirectory),app,StringComparison.OrdinalIgnoreCase),"shortcut working directory is target program directory");
        Check(!LoginShortcut.Enabled(startup,Path.Combine(app,"SomeOtherApp.exe")),"Enabled rejects a different expected target");

        byte[] bytes=File.ReadAllBytes(link);
        DateTime createdUtc=File.GetCreationTimeUtc(link),writtenUtc=File.GetLastWriteTimeUtc(link);
        Quiet("Enabled read is side-effect free",()=>{if(!LoginShortcut.Enabled(startup,target))throw new InvalidOperationException("Enabled unexpectedly false");});
        Check(bytes.SequenceEqual(File.ReadAllBytes(link))&&createdUtc==File.GetCreationTimeUtc(link)&&writtenUtc==File.GetLastWriteTimeUtc(link),"Enabled did not modify created/written timestamps or bytes");
        Thread.Sleep(1100);
        Quiet("enable again is idempotent",()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(bytes.SequenceEqual(File.ReadAllBytes(link))&&createdUtc==File.GetCreationTimeUtc(link)&&writtenUtc==File.GetLastWriteTimeUtc(link),"already-enabled SetEnabled(true) does not rewrite file");

        Quiet("disable removes owned shortcut",()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(!File.Exists(link)&&!Directory.Exists(link)&&!LoginShortcut.Enabled(startup,target),"owned shortcut removed and reports disabled");
        Quiet("disable again is idempotent",()=>LoginShortcut.SetEnabled(false,startup,target));
        Quiet("re-enable after disable works",()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(LoginShortcut.Enabled(startup,target),"recreated shortcut is enabled");
        Quiet("final disable for conflict setup",()=>LoginShortcut.SetEnabled(false,startup,target));

        File.WriteAllText(link,"not a shortcut; user data must survive");
        bytes=File.ReadAllBytes(link);writtenUtc=File.GetLastWriteTimeUtc(link);
        var ex=Capture(()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(Mentions(ex,"已存在")||Mentions(ex,"被占用"),"foreign same-name file refused on enable with readable exception");
        Check(File.Exists(link)&&bytes.SequenceEqual(File.ReadAllBytes(link))&&writtenUtc==File.GetLastWriteTimeUtc(link),"foreign file is not overwritten on enable");
        ex=Capture(()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(Mentions(ex,"已存在")||Mentions(ex,"被占用"),"foreign same-name file refused on disable with readable exception");
        Check(File.Exists(link)&&bytes.SequenceEqual(File.ReadAllBytes(link)),"foreign file is not deleted on disable");
        Check(!LoginShortcut.Enabled(startup,target),"corrupt/foreign file reports not enabled");
        File.Delete(link);

        string other=Path.GetFullPath(Path.Combine(app,"Other.exe"));
        File.WriteAllText(other,"other target");
        WriteForeignShortcut(link,other,"--tray",app);
        var foreignInfo=ReadLink(link);
        ex=Capture(()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(Mentions(ex,"已存在")||Mentions(ex,"被占用"),"existing shortcut to another exe is a conflict");
        ex=Capture(()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(Mentions(ex,"已存在")||Mentions(ex,"被占用"),"foreign shortcut is never deleted");
        Check(ReadLink(link).TargetPath==foreignInfo.TargetPath&&ReadLink(link).Arguments==foreignInfo.Arguments,"foreign shortcut target and arguments unchanged");
        File.Delete(link);

        WriteForeignShortcut(link,target,"--something-else",app);
        Check(!LoginShortcut.Enabled(startup,target),"shortcut to right exe with other arguments is not ours");
        ex=Capture(()=>LoginShortcut.SetEnabled(false,startup,target));
        Check((Mentions(ex,"已存在")||Mentions(ex,"被占用"))&&File.Exists(link),"same exe with different arguments is protected from delete");
        ex=Capture(()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(File.Exists(link)&&ReadLink(link).Arguments=="--something-else","same exe with other arguments is not rewritten");
        File.Delete(link);

        string outside=Path.Combine(root,"outside");
        Directory.CreateDirectory(outside);
        string sentinel=Path.Combine(outside,"keep.txt");
        File.WriteAllText(sentinel,"outside sentinel must survive");
        bool junction=CreateJunction(link,outside);
        if(!junction){
            Console.WriteLine("SKIP reparse-point test: this environment could not create a junction");
        }else{
            try{
                Check(!LoginShortcut.Enabled(startup,target),"junction at shortcut path is not treated as enabled");
                ex=Capture(()=>LoginShortcut.SetEnabled(true,startup,target));
                Check(Mentions(ex,"重解析点")&&Directory.Exists(link)&&(File.GetAttributes(link)&FileAttributes.ReparsePoint)!=0,"enable refuses to overwrite a reparse point");
                ex=Capture(()=>LoginShortcut.SetEnabled(false,startup,target));
                Check(Mentions(ex,"重解析点")&&Directory.Exists(link)&&(File.GetAttributes(link)&FileAttributes.ReparsePoint)!=0,"disable refuses to delete a reparse point");
                Check(File.Exists(sentinel)&&File.ReadAllText(sentinel)=="outside sentinel must survive","junction target contents untouched");
            }finally{RemoveReparseOrEmptyDir(link);}
            Check(!Directory.Exists(link)&&File.Exists(sentinel),"test cleanup removed only junction, not its target");
        }

        Directory.CreateDirectory(link);
        ex=Capture(()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(ex is InvalidOperationException&&Directory.Exists(link),"ordinary directory at shortcut path is a conflict and not removed");
        ex=Capture(()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(ex is InvalidOperationException&&Directory.Exists(link),"ordinary directory at shortcut path is never deleted");
        Directory.Delete(link,false);

        Quiet("enable still works after conflicts cleaned",()=>LoginShortcut.SetEnabled(true,startup,target));
        Check(LoginShortcut.Enabled(startup,target),"final enabled state from overload works");
        Quiet("final cleanup disables test shortcut",()=>LoginShortcut.SetEnabled(false,startup,target));
        Check(!File.Exists(link)&&!LoginShortcut.Enabled(startup,target),"test ended with no shortcut in temp startup folder");
    }

}
