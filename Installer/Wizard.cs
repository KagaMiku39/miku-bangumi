using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;

internal sealed class Window:Form {
    static readonly Color ink=Color.FromArgb(27,48,65),muted=Color.FromArgb(82,102,119),
        teal=Color.FromArgb(0,118,118),pale=Color.FromArgb(240,246,248),mint=Color.FromArgb(215,245,239);
    readonly TextBox path=new TextBox();
    readonly CheckBox desktop=new CheckBox(),startup=new CheckBox(),thunder=new CheckBox(),comet=new CheckBox();
    readonly Label[] steps=new Label[3];
    readonly Panel[] pages=new Panel[3];
    readonly Label title,note,summary,place;
    readonly Button back,next,cancel;
    readonly ProgressBar progress;
    readonly string registered;
    int page;
    bool busy,done;
    static T Put<T>(Control parent,T c,string text,int x,int y,int w,int h) where T:Control{
        c.Text=text;c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    static Label Say(Control p,string s,int x,int y,int w,int h,float size,Color color,bool bold=false){
        return Put(p,new Label{Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),
            ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true},s,x,y,w,h);
    }
    static Button Btn(Control p,string s,int x,int y,int w,bool main,EventHandler click){
        var b=Put(p,new Button{FlatStyle=FlatStyle.Flat,BackColor=main?teal:pale,ForeColor=main?Color.White:ink,Cursor=Cursors.Hand},s,x,y,w,38);
        b.FlatAppearance.BorderSize=0;b.Click+=click;return b;
    }
    static void Choice(Control parent,int y,string name,string hint,CheckBox box,bool present){
        var row=Put(parent,new Panel{BackColor=pale},"",0,y,448,58);
        Say(row,name,15,3,292,28,10,ink,true);
        Say(row,hint,15,29,308,24,9,muted);
        if(box!=null&&!present)Put(row,box,"选装",358,11,80,36);
        else Say(row,present?"已安装":"必需",358,10,84,36,10,teal,true);
    }
    static bool Has(Dependency d){try{return d.Installed();}catch{return false;}}
    internal Window(){
        SuspendLayout();Text="米库追番安装向导";StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;AutoScroll=true;
        BackColor=Color.White;ForeColor=ink;Font=new Font("Microsoft YaHei UI",10);
        ClientSize=new Size(704,490);
        var side=Put(this,new Panel{BackColor=Color.FromArgb(231,247,245)},"",0,0,196,490);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Put(side,new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},"",25,31,49,49);
        Say(side,"米库追番",22,88,165,41,18,ink,true);
        Say(side,"MikuBangumi   0.3.1",24,127,166,26,9,muted);
        string[] labels={"安装位置","选择组件","确认安装"};
        for(int i=0;i<3;i++){
            steps[i]=Say(side,"   0"+(i+1)+"     "+labels[i],13,199+49*i,170,41,10,ink,true);
            pages[i]=Put(this,new Panel(),"",226,86,448,271);
        }
        Say(side,"Windows   /   x64",25,425,155,37,9,muted);
        title=Say(this,"",223,21,454,50,18,ink,true);
        note=Say(this,"",226,360,448,48,9,muted);
        Put(this,new Panel{BackColor=pale},"",196,415,508,1);
        cancel=Btn(this,"取消",226,433,88,false,delegate{Close();});
        back=Btn(this,"上一步",448,433,100,false,delegate{ShowPage(page-1);});
        next=Btn(this,"下一步",559,433,115,true,Advance);
        CancelButton=cancel;AcceptButton=next;
        var loc=pages[0];
        registered=Setup.Registered();
        Say(loc,"程序目录",0,0,315,30,10,ink,true);
        path.BorderStyle=BorderStyle.FixedSingle;path.ReadOnly=registered!=null;
        Put(loc,path,registered??Setup.DefaultTarget,0,44,353,32);
        Btn(loc,"浏览…",361,37,87,false,Browse).Enabled=registered==null;
        Say(loc,registered==null?"此处只设置程序位置。":"已找到现有安装，将在原位置更新。",0,79,445,30,9,muted);
        Say(loc,"快捷方式",0,139,420,30,10,ink,true);
        Put(loc,desktop,"创建桌面快捷方式",1,177,421,33);
        desktop.Checked=true;
        Put(loc,startup,"登录 Windows 后启动并继续下载",1,215,440,34);
        Existing(desktop,Environment.SpecialFolder.DesktopDirectory,"桌面快捷方式");
        Existing(startup,Environment.SpecialFolder.Startup,"启动项");
        var components=pages[1];
        Choice(components,0,"米库追番","包含内置 qBittorrent",null,false);
        Choice(components,67,"PotPlayer","本地视频播放",null,Has(Dependency.Player));
        Choice(components,134,"迅雷","可选下载工具",thunder,Has(Dependency.Thunder));
        Choice(components,201,"比特彗星","可选 BT 下载工具",comet,Has(Dependency.Comet));
        var review=pages[2];
        Say(review,"安装到",0,0,420,25,10,teal,true);
        place=Say(review,"",0,28,446,58,10,ink);
        summary=Say(review,"",0,90,445,132,10,ink);
        progress=Put(review,new ProgressBar(),"",0,236,448,10);progress.Visible=false;
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        ShowPage(0);
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ResumeLayout(true);
        Shown+=delegate{next.Focus();};
    }
    static void Existing(CheckBox c,Environment.SpecialFolder folder,string label){
        if(File.Exists(Path.Combine(Environment.GetFolderPath(folder),Setup.Product+".lnk"))){
            c.Checked=false;c.Enabled=false;c.Visible=false;c.Text=label+"已存在";
            Say(c.Parent,label,1,c.Top,275,c.Height,10,ink);
            Say(c.Parent,"保留",358,c.Top,83,c.Height,10,teal,true);
        }
    }
    void Browse(object sender,EventArgs e){
        using(var dialog=new FolderBrowserDialog{Description="选择安装位置，程序会放在 MikanDesk 子目录中",ShowNewFolderButton=true}){
            if(Directory.Exists(path.Text))dialog.SelectedPath=path.Text;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            string chosen=dialog.SelectedPath;
            path.Text=String.Equals(Path.GetFileName(chosen),"MikanDesk",StringComparison.OrdinalIgnoreCase)?chosen:Path.Combine(chosen,"MikanDesk");
            path.SelectionStart=path.TextLength;path.ScrollToCaret();
        }
    }
    void ShowPage(int n){
        page=n;
        for(int i=0;i<3;i++){
            pages[i].Visible=i==n;steps[i].BackColor=i==n?teal:Color.Transparent;
            steps[i].ForeColor=i==n?Color.White:i<n?teal:muted;
        }
        back.Visible=n>0;next.Text=n==2?"安装":"下一步";
        title.Text=new[]{"安装位置","选择组件","确认安装"}[n];
        note.ForeColor=muted;
        note.Text=n==0?(File.Exists(Path.Combine(Setup.Target,Setup.AppFile))?"更新前请从托盘退出米库追番。":"仅为当前用户安装。"):
            n==1?"仅下载所需组件，自动校验来源。":"BT 下载时会上传。卸载保留视频、设置和下载进度。";
        if(n==2){
            place.Text=Setup.Target;
            var items=new List<string>{"米库追番","内置 qBittorrent","PotPlayer"};
            if(thunder.Checked)items.Add("迅雷");if(comet.Checked)items.Add("比特彗星");
            summary.Text=String.Join("  ·  ",items)+"\r\n\r\n"+(desktop.Enabled?(desktop.Checked?"创建桌面快捷方式":"不创建桌面快捷方式"):"保留桌面快捷方式")+
                "\r\n"+(startup.Enabled?(startup.Checked?"登录后继续下载":"不随系统启动"):"保留原启动项");
            if(!String.Equals(Setup.Target,Setup.DefaultTarget,StringComparison.OrdinalIgnoreCase)&&
               File.Exists(Path.Combine(Setup.DefaultTarget,"state.json"))&&!File.Exists(Path.Combine(Setup.Target,"state.json")))
                note.Text="新目录不迁移订阅和进度。原快捷方式仍指向旧版。";
        }
    }
    async void Advance(object sender,EventArgs e){
        if(busy)return;
        if(done){
            try{Process.Start(new ProcessStartInfo(Path.Combine(Setup.Target,Setup.AppFile)){WorkingDirectory=Setup.Target,UseShellExecute=false});Close();}
            catch{note.Text="请从安装目录打开米库追番。";}return;
        }
        try{
            if(page==0){Setup.Target=Setup.CheckPath(path.Text);ShowPage(1);return;}
            if(page==1){ShowPage(2);return;}
            bool desk=desktop.Checked,auto=startup.Checked,t=thunder.Checked,c=comet.Checked;
            busy=true;back.Enabled=next.Enabled=cancel.Enabled=false;progress.Visible=true;
            title.Text="正在安装";note.Text="校验文件并检查播放器…";
            var p=new Progress<int>(delegate(int v){if(busy)progress.Value=v*8/10;});
            await Task.Run(delegate{Setup.Unpack(true,p,desk,auto);});
            note.Text="正在检查选装组件…";
            var warnings=await Task.Run(delegate{return Setup.Optional(t,c);});
            done=true;progress.Value=100;title.Text="安装完成";back.Visible=false;
            note.Text=warnings.Count==0?"可以开始追番了。":"未安装："+String.Join("、",warnings)+"。可稍后单独安装。";
            next.Text="打开米库追番";cancel.Text="关闭";
        }catch(Exception error){
            if(busy){progress.Visible=false;title.Text="安装未完成";next.Text="重试";}
            note.ForeColor=Color.Firebrick;
            note.Text=error is IOException||error is InvalidDataException?error.Message:"请检查目录权限、文件占用或网络连接。";
        }finally{busy=false;back.Enabled=next.Enabled=cancel.Enabled=true;}
    }
}
