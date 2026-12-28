using System;
using System.Collections.Generic;
using System.IO;

// Compiled with the production installer. Only synthetic payloads, private link
// directories and an injected registration callback are used here.
internal static partial class Setup {
    internal static class TransactionTests {
        static int passed;
        static void Check(bool ok,string name){
            if(!ok)throw new Exception(name);
            Console.WriteLine("PASS "+name);
            passed++;
        }
        static void Fails(Action action,string name){
            try{action();}catch(IOException){Check(true,name);return;}
            throw new Exception("Expected failure: "+name);
        }
        static string Stage(string root,string version){
            var stage=Path.Combine(root,".miku-setup-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(stage,@"qb\translations"));
            foreach(var name in Files){
                var file=Path.Combine(stage,name);
                if(name=="qb/qbittorrent.exe")File.Copy(Path.Combine(root,"Fixture.dll"),file);
                else File.WriteAllText(file,name.StartsWith("qb/")?name:name+version);
            }
            return stage;
        }
        static void FailRegistration(Stack<Action> undo){
            throw new IOException("injected registration failure");
        }
        internal static void Run(string root){
            Target=Path.Combine(root,"安装 目录");
            var desktop=Directory.CreateDirectory(Path.Combine(root,"Desktop")).FullName;
            var startup=Directory.CreateDirectory(Path.Combine(root,"Startup")).FullName;
            var desk=Path.Combine(desktop,Product+".lnk");
            var login=Path.Combine(startup,Product+".lnk");
            var pointer=Path.Combine(Target,"library.path");
            var manifest=Path.Combine(Target,Receipt);
            var app=Path.Combine(Target,AppFile);
            var anime=Path.Combine(root,"Anime");
            AnimeTarget=anime;
            var fresh=Stage(root,"1");
            Fails(delegate{Commit(fresh,desktop,startup,FailRegistration);},"new install rolls back");
            Check(!File.Exists(app)&&!File.Exists(pointer)&&!File.Exists(manifest)&&
                !File.Exists(desk)&&!File.Exists(login),"failed install leaves no program, metadata or links");
            CleanStage(root,fresh);
            Commit(Stage(root,"1"),desktop,startup,delegate{});
            Check(MatchesShortcut(desk,false)&&MatchesShortcut(login,true),"both links target the installed app");
            Check(!MatchesShortcut(desk,true)&&!MatchesShortcut(login,false),"only startup has --tray");
            Check(File.ReadAllText(pointer)==anime,"first library location");
            var state=Path.Combine(Target,"state.json");
            var media=Path.Combine(anime,"episode.mp4");
            File.WriteAllText(state,"subscription");File.WriteAllText(media,"media");
            File.WriteAllText(pointer,anime+"\r\n",new System.Text.UTF8Encoding(true));
            var oldPointer=Hash(pointer);
            var oldReceipt=Hash(manifest);
            var oldApp=Hash(app);
            var oldDesk=Hash(desk);
            var oldLogin=Hash(login);
            AnimeTarget=Path.Combine(root,@"other\Anime");
            var stage=Stage(root,"2");
            bool registered=false;
            Fails(delegate{Commit(stage,null,null,delegate(Stack<Action> undo){
                registered=true;
                Check(Hash(app)!=oldApp&&Hash(manifest)!=oldReceipt&&File.ReadAllText(pointer)==AnimeTarget,
                    "late failure occurs after publishing program, receipt and library");
                FailRegistration(undo);
            });},"late registration failure");
            Check(registered&&Hash(pointer)==oldPointer&&Hash(manifest)==oldReceipt&&Hash(app)==oldApp,
                "upgrade rollback restores original bytes including BOM");
            CleanStage(root,stage);
            AnimeTarget=Path.Combine(Target,"Anime");
            Fails(delegate{Commit(Stage(root,"2"),null,null,delegate{});},"nested media rejected");
            AnimeTarget=anime;
            using(var locked=new FileStream(pointer,FileMode.Open,FileAccess.Read,FileShare.None)){
                Fails(delegate{Commit(Stage(root,"2"),null,null,delegate{});},"locked library fails before replacement");
            }
            Check(Hash(app)==oldApp&&Hash(manifest)==oldReceipt&&Hash(pointer)==oldPointer,"failed preflight preserves install");
            Commit(Stage(root,"2"),null,null,delegate{});
            Check(Hash(app)!=oldApp&&Hash(manifest)!=oldReceipt&&Hash(pointer)==oldPointer,
                "upgrade preserves unchanged library pointer byte for byte");
            Check(Hash(desk)==oldDesk&&Hash(login)==oldLogin&&MatchesShortcut(desk,false)&&MatchesShortcut(login,true),
                "upgrade preserves both working links");
            Check(File.ReadAllText(state)=="subscription"&&File.ReadAllText(media)=="media","subscription and video unchanged");
            var prior=Target;
            Target=Path.Combine(root,"elsewhere");
            Check(!MatchesShortcut(desk,false)&&!MatchesShortcut(login,true),"stale links are not current");
            Target=prior;
            File.WriteAllText(login,"foreign");
            var current=Hash(app);
            Fails(delegate{Commit(Stage(root,"3"),null,startup,delegate{});},"racing foreign link blocks replacement");
            Check(Hash(app)==current&&File.ReadAllText(login)=="foreign","foreign file and previous version retained");
            AnimeTarget=Path.Combine(root,@"other\anime");
            Commit(Stage(root,"3"),null,null,delegate{});
            var destination=Path.Combine(root,@"other\Anime");
            Check(File.ReadAllText(pointer)==destination&&Directory.Exists(destination)&&File.ReadAllText(media)=="media",
                "explicit new library uses Host spelling and retains old video");
            RunOwnedAdoption(root);
            RunLegacyAdoption(root);
            Console.WriteLine("Installer transaction tests: "+passed+" passed");
        }
        static void RunOwnedAdoption(string root){
            // A fresh install into a folder that already holds a byte-identical
            // shipped file must adopt that file into the receipt; otherwise a
            // later update that changes the file refuses it as unowned and an
            // uninstall leaves it behind.
            var target=Path.Combine(root,"adopt");
            Directory.CreateDirectory(target);
            var resource=Path.Combine(target,"miku.jpg");
            File.WriteAllText(resource,"miku.jpg1");
            Target=target;AnimeTarget=null;
            Commit(Stage(root,"1"),null,null,delegate{});
            var receipt=File.ReadAllLines(Path.Combine(target,Receipt));
            Check(Array.Exists(receipt,l=>l.EndsWith(" miku.jpg",StringComparison.Ordinal)),
                "pre-existing identical payload file is recorded as owned");
            Commit(Stage(root,"2"),null,null,delegate{});
            Check(File.ReadAllText(resource)=="miku.jpg2","recorded pre-existing file updates with a later version");
        }
        static void RunLegacyAdoption(string root){
            // A pre-receipt installation upgraded in place keeps ownership of
            // files that happen to already match the new payload, so the next
            // update can still replace them when that resource changes.
            var target=Path.Combine(root,"legacy");
            Directory.CreateDirectory(target);
            File.Copy(Path.Combine(root,"MikuFixture.dll"),Path.Combine(target,AppFile));
            var resource=Path.Combine(target,"miku.jpg");
            File.WriteAllText(resource,"miku.jpg1");
            Target=target;AnimeTarget=null;
            Commit(Stage(root,"1"),null,null,delegate{});
            var receipt=File.ReadAllLines(Path.Combine(target,Receipt));
            Check(Array.Exists(receipt,l=>l.EndsWith(" miku.jpg",StringComparison.Ordinal)),
                "legacy upgrade records identical shipped files as owned");
            Commit(Stage(root,"2"),null,null,delegate{});
            Check(File.ReadAllText(resource)=="miku.jpg2","legacy-owned file updates with a later version");
        }
    }
}

static class InstallerTestRunner {
    [STAThread]
    static int Main(){
        try{
            var root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            Setup.TransactionTests.Run(root);
            Setup.AppUpdateTests.Run(root);
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
