// Compile only with Wizard.cs. No production registry, package or uninstaller.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Reflection;

class Dependency {
    public static Dependency Player=new Dependency(),Vlc=new Dependency(),Thunder=new Dependency(),Comet=new Dependency();
    public bool Installed(){return Setup.Update&&this==Player;}
}
class Setup {
    public static bool Update;
    public static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Case-"+Guid.NewGuid().ToString("N").Substring(0,10));
    public static string DefaultTarget=Path.Combine(Root,"Program"),
        DefaultAnimeTarget=Path.Combine(Root,"Anime"),Target,AnimeTarget;
    public const string Product="WizardFixture",AppFile="Fixture.exe";
    public static string Registered(){return Update?DefaultTarget:null;}
    public static bool MatchesShortcut(string p,bool startup){return false;}
    public static string CheckPath(string p){return p;}
    public static string CheckAnimePath(string p){return p;}
    public static void CheckSeparate(string a,string b){}
    public static void Unpack(bool install,IProgress<int> progress,bool desk,bool auto){}
    public static List<string> Optional(bool player,bool vlc,bool thunder,bool comet){return new List<string>();}
}
class WizardTests {
    static Window w;
    static T Field<T>(string name){return (T)typeof(Window).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(w);}
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static void Shot(string name){
        Application.DoEvents();
        using(var b=new Bitmap(w.Width,w.Height)){
            w.DrawToBitmap(b,new Rectangle(0,0,w.Width,w.Height));
            b.Save(Path.Combine(Setup.Root,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Wait(string title){
        for(int i=0;i<300&&Field<bool>("busy");i++){Application.DoEvents();System.Threading.Thread.Sleep(20);}
        Check(Field<Label>("title").Text==title,title);
    }
    [STAThread] static int Main(){
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Control.CheckForIllegalCrossThreadCalls=true;
        int code=1;
        using(var timer=new Timer{Interval=1}){
            timer.Tick+=delegate{
                timer.Stop();
                try{code=Run();}finally{Application.ExitThread();}
            };
            timer.Start();Application.Run();
        }
        return code;
    }
    static int Run(){
        try{

            Directory.CreateDirectory(Setup.DefaultTarget);
            Directory.CreateDirectory(Setup.DefaultAnimeTarget);
            File.WriteAllText(Path.Combine(Setup.DefaultTarget,"library.path"),Setup.DefaultAnimeTarget);
            File.WriteAllText(Path.Combine(Setup.DefaultTarget,"Uninstall.ps1"),"exit 0");
            File.WriteAllText(Path.Combine(Setup.DefaultAnimeTarget,"keep.txt"),"keep");
            foreach(bool update in new[]{false,true}){
                Setup.Update=update;
                using(w=new Window()){
                    w.Opacity=0;w.ShowInTaskbar=false;w.Show();Application.DoEvents();
                    var next=Field<Button>("next");
                    string verb=update?"更新":"安装";
                    Shot(update?"update":"install");
                    Check(w.Text.Contains(verb)&&Field<Label[]>("steps")[2].Text.Contains(verb),"mode "+verb);
                    Check(Field<Button>("uninstall").Visible==update,"uninstall only on update entry");
                    next.PerformClick();
                    foreach(var key in new[]{"player","vlc","thunder","comet"}){
                        var c=Field<CheckBox>(key);if(c.Parent!=null)c.Checked=true;
                    }
                    Shot(update?"existing":"choices");
                    next.PerformClick();Shot(update?"review-update":"review-install");
                    Check(Field<Label>("bt").Visible&&Field<Label>("bt").Text.Contains("BT")&&Field<Label>("summary").Text.Contains("比特彗星"),"review "+verb);
                    Check(!Field<Button>("uninstall").Visible&&Field<Label>("programLabel").Text.Contains("可用")&&
                        Field<Label>("mediaLabel").Text.Contains("可用")&&(!update||Field<Label>("summary").Text.Contains("保留已安装组件：PotPlayer")),"space and retained components");
                    next.PerformClick();Wait(verb+"完成");Shot(update?"updated":"installed");
                    Check(Field<Button>("cancel").Text=="关闭"&&!Field<Button>("back").Visible,"finish "+verb);
                }
            }
            using(w=new Window()){
                w.Opacity=0;w.ShowInTaskbar=false;w.Show();Application.DoEvents();
                Field<Button>("uninstall").PerformClick();Shot("remove");
                Console.WriteLine("Focus "+(w.ActiveControl==null?"none":w.ActiveControl.Text));
                Check(w.Text.Contains("卸载")&&w.AcceptButton==Field<Button>("cancel")&&w.ActiveControl==Field<Button>("cancel")&&!Field<CheckBox>("uninstallAnime").Checked,"safe uninstall");
                var warning=Field<Label>("note").Text;
                Check(warning.Contains("永久删除")&&warning.Contains("整个番剧目录")&&warning.Contains("其他文件"),"uninstall scope and residual files");
                var cancel=Field<Button>("cancel");
                Check(cancel.FlatAppearance.BorderSize==2,"cancel focus indicator");
                w.ActiveControl=Field<Button>("next");
                Check(cancel.FlatAppearance.BorderSize==0,"indicator follows focus");
                w.ActiveControl=cancel;
                Setup.Update=false;
                Field<Button>("next").PerformClick();Wait("卸载完成");Shot("removed");
                Check(Field<Label>("result").Text.Contains(Setup.DefaultTarget)&&Field<Label>("note").Text.Contains("程序目录"),"remaining program directory is identified");
                Check(!Field<Button>("cancel").Visible&&File.Exists(Path.Combine(Setup.DefaultAnimeTarget,"keep.txt")),"single close and retained fixture");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
