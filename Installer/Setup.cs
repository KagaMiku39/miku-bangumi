using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("米库追番安装程序")]
[assembly: AssemblyProduct("米库追番")]

internal static partial class Setup {
    internal const string Product = "米库追番";
    internal const string AppFile = "MikuBangumi.exe";
    internal static readonly string Target = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MikanDesk");
    private static readonly string[] Files = {
        AppFile, "使用说明.txt", "miku.jpg", "miku-float.jpg", "miku-ball.jpg", "miku-mini.jpg", "miku-tray.ico", "qb/qbittorrent.exe", "qb/qt.conf",
        "qb/translations/qtbase_zh_CN.qm", "qb/COPYING", "qb/SOURCE.txt","Uninstall.ps1"
    };
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private const long Limit = 512L * 1024 * 1024;

    [STAThread]
    private static int Main(string[] args) {
#if SANDBOX
        if(Environment.UserName!="WDAGUtilityAccount")return 8;
        if(args.Length==1&&args[0]=="--sandbox"){
            try{
                Unpack(true,null,true,true);
                if(File.Exists(@"C:\test-optional")){
                    var skipped=Optional(true,true);
                    if(skipped.Count!=2)return 12;
                }
                return 0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex);return 9;}
        }
#endif
        // Verification exits before UI, application launch, shortcuts or installation.
        if (args.Length != 0) {
            if (args.Length != 1 || args[0] != "--verify") return 2;
            try { Unpack(false, null); return 0; }
            catch { return 10; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (!Environment.Is64BitOperatingSystem || Environment.OSVersion.Version.Major < 10) {
            MessageBox.Show("请在 64 位 Windows 10 或 11 上运行。", Product);
            return 1;
        }
        Application.Run(new Window());
        return 0;
    }
    internal static List<string> Optional(bool thunder,bool comet){
        var warnings=new List<string>();
        foreach(var dep in new[]{thunder?Dependency.Thunder:null,comet?Dependency.Comet:null}){
            if(dep==null)continue;
            try{dep.Ensure();}catch{warnings.Add(dep.Label);}
        }
        return warnings;
    }
    internal static bool Occupied(string path) {
        try { File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
    private static Stream Resource(string name) {
        Stream file = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (file == null) throw new InvalidDataException("安装资源缺失。");
        return file;
    }
    private static void Require(bool ok) {
        if (!ok) throw new InvalidDataException("安装文件未通过完整性校验，请重新获取安装包。");
    }
    private static void DirectoryOnly(string path) {
        const FileAttributes mask = FileAttributes.Directory | FileAttributes.ReparsePoint;
        Require((File.GetAttributes(path) & mask) == FileAttributes.Directory);
    }
    private static void Extract(string root, IProgress<int> progress) {
        // The output paths come from the compile-time list, never from the zip.
        string qb = Path.Combine(root, "qb");
        string translations = Path.Combine(qb,"translations");
        Directory.CreateDirectory(qb);
        DirectoryOnly(qb);
        Directory.CreateDirectory(translations);
        DirectoryOnly(translations);
        using (Stream payload = Resource("Payload"))
        using (var zip = new ZipArchive(payload, ZipArchiveMode.Read, false, Utf8))
        using (var hashes = new StreamReader(Resource("Digests"), Utf8, false))
        using (var sha = SHA256.Create()) {
            Require(zip.Entries.Count == Files.Length);
            long total = 0, done = 0;
            for (int i=0; i<Files.Length; ++i) {
                var entry = zip.Entries[i];
                Require(entry.FullName == Files[i] && entry.Length > 0 && entry.Length <= Limit);
                total += entry.Length;
            }
            Require(total <= Limit*2);
            long reported = -1;
            byte[] buf = new byte[131072];
            for (int i=0; i<Files.Length; ++i) {
                var entry = zip.Entries[i];
                string dest = Path.Combine(root,Files[i].Replace('/','\\'));
                DirectoryOnly(root);
                if (Files[i].StartsWith("qb/",StringComparison.Ordinal)) DirectoryOnly(qb);
                DirectoryOnly(Path.GetDirectoryName(dest));
                using (var input = entry.Open())
                using (var output = new FileStream(dest,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)) {
                    int count;
                    while ((count = input.Read(buf,0,buf.Length)) > 0) {
                        Require(output.Position + count <= entry.Length);
                        output.Write(buf,0,count);
                        done += count;
                        long percent = done * 99 / total;
                        if (progress != null && percent != reported) {
                            reported = percent;
                            progress.Report((int)percent);
                        }
                    }
                    Require(output.Position == entry.Length);
                    output.Flush(true);
                    output.Position = 0;
                    string digest = BitConverter.ToString(sha.ComputeHash(output)).Replace("-","");
                    Require(hashes.ReadLine() == digest + " " + Files[i]);
                }
            }
            Require(hashes.ReadLine() == null);
        }
    }
    private static void CleanStage(string parent, string root) {
        // No recursive deletion and no following directory junctions.
        if (!Directory.Exists(root)) return;
        Require(String.Equals(Path.GetDirectoryName(root),parent,StringComparison.OrdinalIgnoreCase));
        Require(Path.GetFileName(root).StartsWith(".miku-setup-",StringComparison.Ordinal));
        DirectoryOnly(root);
        string qb = Path.Combine(root,"qb");
        string translations = Path.Combine(qb,"translations");
        if (Directory.Exists(qb)) DirectoryOnly(qb);
        if (Directory.Exists(translations)) DirectoryOnly(translations);
        foreach (string f in Files) {
            string path = Path.Combine(root,f.Replace('/','\\'));
            if (File.Exists(path)) File.Delete(path);
        }
        File.Delete(Path.Combine(root,Receipt));
        if (Directory.Exists(translations)) Directory.Delete(translations,false);
        if (Directory.Exists(qb)) Directory.Delete(qb,false);
        Directory.Delete(root,false);
    }
    internal static void Unpack(bool install,IProgress<int> progress,bool desktop=false,bool startup=false){
        string parent=Path.GetFullPath(install?Path.GetDirectoryName(Target):Path.GetTempPath()).TrimEnd('\\');
        string root=Path.Combine(parent,".miku-setup-"+Guid.NewGuid().ToString("N"));
        Require(!Occupied(root));Directory.CreateDirectory(root);
        try{
            DirectoryOnly(root);
            Extract(root,progress);
            if(install){
                Dependency.Player.Ensure();
                Commit(root,desktop,startup);
            }
        }finally{CleanStage(parent,root);}
    }
    internal static bool Shortcut(Environment.SpecialFolder folder,bool startup) {
        try {
            string dir = Environment.GetFolderPath(folder);
            if (String.IsNullOrEmpty(dir)) return false;
            string link = Path.Combine(dir,Product + ".lnk");
            if (Occupied(link)) return false;
            string temp = Path.Combine(dir, ".miku-link-" + Guid.NewGuid().ToString("N")+".lnk");
            string app = Path.Combine(Target, AppFile);
            try {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                dynamic shortcut = shell.CreateShortcut(temp);
                shortcut.TargetPath = app;
                shortcut.WorkingDirectory = Target;
                shortcut.Description = Product;
                shortcut.Arguments = startup ? "--tray" : "";
                shortcut.IconLocation = app + ",0";
                shortcut.Save();
                File.Move(temp,link);
                return true;
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        } catch { return false; }
    }
}

internal sealed class Window : Form {
    private readonly Label title = new Label();
    private readonly Label status = new Label();
    private readonly CheckBox desktop=new CheckBox{Checked=true};
    private readonly CheckBox thunder=new CheckBox();
    private readonly CheckBox comet=new CheckBox();
    private readonly CheckBox startup = new CheckBox();
    private readonly Button next = new Button();
    private readonly Button cancel = new Button();
    private readonly ProgressBar bar = new ProgressBar();
    private bool installed, busy;
    private static readonly Color Navy = Color.FromArgb(28,49,77);
    private static readonly Color Teal = Color.FromArgb(0,119,119);
    private void Add(Control c, string text, int x, int y, int width, int height) {
        c.SetBounds(x,y,width,height);
        c.Text = text;
        Controls.Add(c);
    }
    internal Window() {
        SuspendLayout();
        Text = Setup.Product + "安装程序";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.White;
        ForeColor = Navy;
        Font = new Font("Microsoft YaHei UI",10);
        ClientSize = new Size(534,469);
        Add(title, "安装米库追番",26,23,360,40);
        title.Font = new Font(Font.FontFamily,18,FontStyle.Bold);
        Add(new Label { ForeColor=Teal, Font=new Font("Segoe UI",11,FontStyle.Bold),TextAlign=ContentAlignment.MiddleRight },
            "MIKU   /   01",375,24,130,33);
        Add(new Label(), "必装内置 qBittorrent 和 PotPlayer，已安装的组件将跳过。",28,75,477,26);
        Add(new TextBox {ReadOnly=true, BackColor=Color.WhiteSmoke,BorderStyle=BorderStyle.FixedSingle},
            Setup.Target,28,107,478,31);
        Add(desktop,"桌面快捷方式",28,146,218,30);
        Add(startup,"登录后启动并继续下载",249,146,260,30);
        Add(thunder,"选装迅雷",28,184,218,30);
        Add(comet,"选装比特彗星",249,184,260,30);
        Add(new Label{ForeColor=Color.SlateGray},"缺少的播放器和选装软件将从官网下载并校验，可能需要确认。\r\nBT 下载时会上传。卸载保留视频、进度、设置和独立软件。",28,226,478,64);
        Add(bar,"",28,297,478,10);
        bar.Visible=false;
        Add(status,"首次运行时请在「设置」绑定自己的蜜柑订阅。",28,319,478,72);
        status.ForeColor=Teal;
        Add(cancel,"取消",237,404,107,39);
        Add(next,"安装",356,404,150,39);
        foreach (Button b in new[]{cancel,next}) {
            b.FlatStyle=FlatStyle.Flat;
            b.FlatAppearance.BorderSize=0;
            b.Cursor=Cursors.Hand;
        }
        next.BackColor=Teal;
        next.ForeColor=Color.White;
        cancel.BackColor=Color.FromArgb(233,241,246);
        next.Click+=Go;
        cancel.Click+=delegate { Close(); };
        CancelButton=cancel;
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        if(Directory.Exists(Setup.Target)){
            title.Text="安装或更新米库追番";
            status.Text="将保留现有下载与设置。更新前请从托盘退出米库追番。";
            if(File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Setup.Product+".lnk"))){
                startup.Text="保留现有启动项";startup.Enabled=false;
            }
        }
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ResumeLayout(true);
    }
    private async void Go(object sender,EventArgs e) {
        if (busy) return;
        if (installed) {
            try {
                var info=new ProcessStartInfo(Path.Combine(Setup.Target,Setup.AppFile));
                info.WorkingDirectory=Setup.Target;
                info.UseShellExecute=false;
                Process.Start(info);
                Close();
            } catch { status.Text="程序未启动。请从安装目录打开 MikuBangumi.exe。"; }
            return;
        }
        busy=true;
        desktop.Enabled=thunder.Enabled=comet.Enabled=startup.Enabled=cancel.Enabled=next.Enabled=false;
        status.Text="正在解包并核对文件完整性…";
        bar.Visible=true;
        try {
            var p=new Progress<int>(delegate(int value){if(!installed)bar.Value=value;});
            bool desk=desktop.Checked,auto=startup.Checked;
            status.Text="正在验证文件并检查 PotPlayer，首次下载可能需要几分钟…";
            await Task.Run(delegate {Setup.Unpack(true,p,desk,auto);});
            installed=true;
            bar.Value=100;
            bool useThunder=thunder.Checked,useComet=comet.Checked;
            status.Text="正在检查选装软件，请完成官方安装窗口中的确认…";
            var warnings=await Task.Run(delegate{return Setup.Optional(useThunder,useComet);});
            title.Text="安装完成";
            status.Text=warnings.Count==0?"可以打开米库追番，开始设置订阅。":
                "程序已安装，未能完成选装"+String.Join("和",warnings)+"。可在设置中指定现有客户端。";
            cancel.Text="关闭";
            next.Text="打开米库追番";
            next.Enabled=true;
        } catch (Exception error) {
            bar.Visible=false;
            title.Text="未能安装";
            status.Text=error is InvalidDataException||error is IOException?error.Message:
                "请检查官方源连接、安装权限或文件占用后重试。";
            cancel.Text="关闭";
            next.Enabled=startup.Enabled=desktop.Enabled=thunder.Enabled=comet.Enabled=true;
        } finally { busy=false;cancel.Enabled=true; }
    }
}
