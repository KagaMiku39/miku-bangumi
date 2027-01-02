using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;

internal sealed class Window:Form {
    static readonly Color ink=Color.FromArgb(27,48,65),muted=Color.FromArgb(82,102,119),
        teal=Color.FromArgb(0,116,125),pale=Color.FromArgb(242,246,249),mint=Color.FromArgb(215,245,239);
    readonly TextBox path=new TextBox();
    readonly TextBox animePath=new TextBox();
    readonly CheckBox desktop=new CheckBox(),startup=new CheckBox(),player=new CheckBox(),vlc=new CheckBox(),thunder=new CheckBox(),comet=new CheckBox();
    readonly Label[] steps=new Label[3];
    readonly Panel[] pages=new Panel[3];
    readonly Label title,note,summary,place,library;
    readonly Button back,next,cancel,uninstall;
    readonly ProgressBar progress;
    readonly Panel uninstallPage;
    readonly Label uninstallInfo,animeInfo,result,programLabel,mediaLabel,bt;
    readonly List<string> installed=new List<string>();
    static string Space(string folder){
        try{
            if(folder.Length<3||folder[1]!=':'||folder[2]!='\\')return "可用空间未知";
            var drive=new DriveInfo(folder.Substring(0,3));
            if(drive.DriveType!=DriveType.Fixed)return "可用空间未知";
            return drive.Name.Substring(0,2)+" 可用 "+(drive.AvailableFreeSpace/1073741824d).ToString("0.0")+" GiB";
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        return "可用空间未知";
    }
    void Finish(string action,string details){
        title.Text=action+"完成";Text="米库追番 · "+title.Text;
        foreach(var panel in pages)panel.Visible=false;
        foreach(var step in steps)step.Visible=false;
        uninstallPage.Visible=back.Visible=uninstall.Visible=false;
        result.Text=details;result.Visible=true;
        next.BackColor=teal;next.ForeColor=Color.White;
        next.Enabled=true;AcceptButton=next;
    }
    readonly ProgressBar uninstallProgress;
    readonly CheckBox uninstallAnime=new CheckBox(),uninstallComponents=new CheckBox();
    readonly string registered;
    int page;
    bool busy,done,uninstallMode,uninstalled;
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
    void Choice(Control parent,int y,string name,string hint,CheckBox box,bool present){
        if(present)installed.Add(name);
        var row=Put(parent,new Panel{BackColor=pale},"",0,y,448,58);
        Say(row,name,15,3,292,28,10,ink,true);
        Say(row,hint,15,29,308,24,9,muted);
        if(box!=null&&!present)Put(row,box,"选装",358,11,80,36);
        else Say(row,present?"已安装":"必需",358,10,84,36,10,teal,true);
    }
    static bool Has(Dependency d){try{return d.Installed();}catch{return false;}}
    internal Window(){
        SuspendLayout();registered=Setup.Registered();Text=registered==null?"米库追番安装向导":"米库追番更新向导";StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;AutoScroll=true;
        BackColor=Color.White;ForeColor=ink;Font=new Font("Microsoft YaHei UI",10);
        ClientSize=new Size(704,570);
        var side=Put(this,new Panel{BackColor=Color.FromArgb(235,247,248)},"",0,0,196,570);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Put(side,new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},"",25,31,49,49);
        Say(side,"米库追番",22,88,165,41,18,ink,true);
        Say(side,"MikuBangumi",24,127,166,26,9,muted);
        string[] labels=registered==null?new[]{"安装位置","选择组件","确认安装"}:new[]{"更新位置","选择组件","确认更新"};
        for(int i=0;i<3;i++){
            steps[i]=Say(side,"   0"+(i+1)+"     "+labels[i],13,199+49*i,170,41,10,ink,true);
            pages[i]=Put(this,new Panel(),"",226,86,448,335);
        }
        result=Say(this,"",226,86,448,335,10,ink);result.Visible=false;
        uninstallPage=Put(this,new Panel(),"",226,86,448,335);uninstallPage.Visible=false;
        uninstallInfo=Say(uninstallPage,"",0,0,448,98,10,ink);
        Say(uninstallPage,"卸载选项",0,104,448,28,10,ink,true);
        Put(uninstallPage,uninstallAnime,"同时清空番剧目录（含视频，不可恢复）",0,140,448,34);
        Put(uninstallPage,uninstallComponents,"同时卸载检测到的播放器/下载组件",0,182,448,34);
        animeInfo=Say(uninstallPage,"",0,226,448,76,9,muted);
        uninstallProgress=Put(uninstallPage,new ProgressBar(),"",0,313,448,10);uninstallProgress.Visible=false;
        Say(side,"Windows   /   x64",25,505,155,37,9,muted);
        title=Say(this,"",223,21,454,50,18,ink,true);
        note=Say(this,"",226,430,448,46,9,muted);
        Put(this,new Panel{BackColor=pale},"",196,488,508,1);
        cancel=Btn(this,"取消",226,507,88,false,delegate{Close();});
        back=Btn(this,"上一步",448,507,100,false,delegate{ShowPage(page-1);});
        next=Btn(this,"下一步",559,507,115,true,Advance);
        uninstall=Btn(side,"卸载米库追番",24,437,148,false,AskUninstall);
        uninstall.ForeColor=Color.Firebrick;uninstall.BackColor=Color.MistyRose;

        CancelButton=cancel;AcceptButton=next;
        var loc=pages[0];
        if(registered!=null)Say(loc,"更新前请先退出米库追番。",0,307,448,27,9,Color.SaddleBrown,true);
        var programSpace=Say(loc,"",0,0,448,30,10,ink,true);
        path.BorderStyle=BorderStyle.None;path.ReadOnly=registered!=null;path.BackColor=pale;path.ForeColor=ink;
        var pathFrame=Put(loc,new Panel{BackColor=pale},"",0,36,353,38);
        Put(pathFrame,path,registered??Setup.DefaultTarget,9,8,335,22);
        Btn(loc,"更改…",361,36,87,false,Browse).Enabled=registered==null;
        Say(loc,"启动选项",0,192,420,30,10,ink,true);
        Put(loc,desktop,"创建桌面快捷方式",1,232,421,33);
        desktop.Checked=true;
        Put(loc,startup,"开机启动并继续下载",1,272,440,34);
        var mediaSpace=Say(loc,"",0,96,448,30,10,ink,true);
        string initialAnime=Setup.DefaultAnimeTarget;
        try{
            string saved=Path.Combine(path.Text,"library.path");
            if(File.Exists(saved))initialAnime=File.ReadAllText(saved).Trim();
        }catch(IOException){initialAnime="";}catch(UnauthorizedAccessException){initialAnime="";}
        animePath.BorderStyle=BorderStyle.None;animePath.BackColor=pale;animePath.ForeColor=ink;
        var animeFrame=Put(loc,new Panel{BackColor=pale},"",0,132,353,38);
        Put(animeFrame,animePath,initialAnime,9,8,335,22);
        Btn(loc,"更改…",361,132,87,false,BrowseAnime);
        EventHandler refreshSpace=delegate{
            programSpace.Text="程序目录    "+Space(path.Text);
            mediaSpace.Text="下载目录    "+Space(animePath.Text);
        };
        path.TextChanged+=refreshSpace;animePath.TextChanged+=refreshSpace;refreshSpace(null,EventArgs.Empty);
        Existing(desktop,Environment.SpecialFolder.DesktopDirectory,"桌面快捷方式");
        Existing(startup,Environment.SpecialFolder.Startup,"启动项");
        var components=pages[1];
        Choice(components,0,registered==null?"米库追番":"米库追番（更新）","内置 qBittorrent",null,false);
        Choice(components,67,"PotPlayer","播放器",player,Has(Dependency.Player));
        Choice(components,134,"VLC media player","播放器",vlc,Has(Dependency.Vlc));
        Choice(components,201,"迅雷","外部下载器 · 添加任务需确认",thunder,Has(Dependency.Thunder));
        Choice(components,268,"比特彗星","外部 BT 下载器",comet,Has(Dependency.Comet));
        var review=pages[2];
        programLabel=Say(review,"程序目录",0,0,420,25,10,teal,true);
        place=Say(review,"",0,27,446,50,10,ink);
        mediaLabel=Say(review,"下载目录",0,85,420,25,10,teal,true);
        library=Say(review,"",0,112,446,50,10,ink);
        Put(review,new Panel{BackColor=pale},"",0,175,448,2);
        summary=Say(review,"",0,185,445,112,10,ink);
        bt=Say(review,"BT 下载时可能向其他用户上传分片。",0,299,448,30,9,Color.SaddleBrown,true);
        progress=Put(review,new ProgressBar(),"",0,313,448,9);progress.Visible=false;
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
        using(var dialog=new FolderBrowserDialog{Description="选择安装位置，程序会放在 MikuBangumi 子目录中",ShowNewFolderButton=true}){
            if(Directory.Exists(path.Text))dialog.SelectedPath=path.Text;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            string chosen=dialog.SelectedPath;
            path.Text=String.Equals(Path.GetFileName(chosen),"MikuBangumi",StringComparison.OrdinalIgnoreCase)?chosen:Path.Combine(chosen,"MikuBangumi");
            path.SelectionStart=path.TextLength;path.ScrollToCaret();
        }
    }
    void BrowseAnime(object sender,EventArgs e){
        using(var dialog=new FolderBrowserDialog{Description="选择番剧下载目录，实际保存在 Anime 子文件夹中",ShowNewFolderButton=true}){
            if(Directory.Exists(animePath.Text))dialog.SelectedPath=animePath.Text;
            else try{if(Directory.Exists(Path.GetDirectoryName(animePath.Text)))dialog.SelectedPath=Path.GetDirectoryName(animePath.Text);}catch(ArgumentException){}
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            string chosen=dialog.SelectedPath;
            animePath.Text=String.Equals(Path.GetFileName(chosen),"Anime",StringComparison.OrdinalIgnoreCase)?chosen:Path.Combine(chosen,"Anime");
            animePath.SelectionStart=animePath.TextLength;animePath.ScrollToCaret();
        }
    }
    void AskUninstall(object sender,EventArgs e){
        if(busy||string.IsNullOrEmpty(registered))return;
        string script=Path.Combine(registered,"Uninstall.ps1");
        if(!File.Exists(script)){note.ForeColor=Color.Firebrick;note.Text="未找到已安装的卸载脚本，无法执行卸载。";return;}
        uninstallMode=true;uninstallPage.Visible=true;Text="米库追番卸载向导";
        foreach(var step in steps)step.Visible=false;
        AcceptButton=cancel;
        next.BackColor=Color.Firebrick;
        foreach(var panel in pages)panel.Visible=false;
        string anime="";
        try{string saved=Path.Combine(registered,"library.path");if(File.Exists(saved))anime=File.ReadAllText(saved).Trim();}catch(IOException){}
        bool hasAnime=anime.Length>0&&Directory.Exists(anime)&&Directory.GetFileSystemEntries(anime).Length>0;
        uninstallAnime.Enabled=hasAnime;uninstallAnime.Checked=false;
        if(hasAnime)uninstallAnime.Text="同时清空番剧目录（含视频，不可恢复）";
        else{uninstallAnime.Text=anime.Length>0?"番剧目录当前为空或不存在，无需清空":"未找到番剧下载目录";}
        var installedNames=new List<string>();
        if(Has(Dependency.Player))installedNames.Add("PotPlayer");
        if(Has(Dependency.Vlc))installedNames.Add("VLC");
        if(Has(Dependency.Thunder))installedNames.Add("迅雷");
        if(Has(Dependency.Comet))installedNames.Add("比特彗星");
        uninstallComponents.Enabled=installedNames.Count>0;uninstallComponents.Checked=false;
        uninstallComponents.Text=installedNames.Count>0?"同时卸载已检测到的组件："+String.Join("、",installedNames):"未检测到可选播放器/下载组件";
        uninstallInfo.Text="程序目录\r\n"+registered;
        animeInfo.Text=hasAnime?"番剧目录\r\n"+anime:"";
        title.Text="卸载米库追番";
        note.ForeColor=Color.Firebrick;
        note.Text="订阅、设置、缓存和下载记录将永久删除。程序目录可能留有其他文件。\r\n默认保留整个番剧目录和独立组件。";
        back.Visible=false;uninstall.Visible=false;next.Text="开始卸载";next.Enabled=true;cancel.Text="取消";
        cancel.FlatAppearance.BorderColor=teal;
        cancel.Enter+=delegate{cancel.FlatAppearance.BorderSize=2;};
        cancel.Leave+=delegate{cancel.FlatAppearance.BorderSize=0;};
        ActiveControl=cancel;cancel.Focus();
        cancel.FlatAppearance.BorderSize=cancel.ContainsFocus?2:0;
    }
    async Task RunUninstall(){
        bool clearAnime=uninstallAnime.Enabled&&uninstallAnime.Checked;
        bool removeComponents=uninstallComponents.Enabled&&uninstallComponents.Checked;
        busy=true;back.Enabled=next.Enabled=cancel.Enabled=false;uninstallAnime.Enabled=false;uninstallComponents.Enabled=false;
        uninstallProgress.Visible=true;uninstallProgress.Style=ProgressBarStyle.Marquee;
        title.Text="正在卸载";note.ForeColor=muted;note.Text="正在清理程序数据"+(removeComponents?"并卸载组件":"")+"，请稍候…";
        try{
            string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            string script=Path.Combine(registered,"Uninstall.ps1");
            var info=new ProcessStartInfo(ps){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetTempPath(),RedirectStandardError=true,RedirectStandardOutput=true};
            info.Arguments="-NoProfile -ExecutionPolicy Bypass -File \""+script+"\" -Silent"+(clearAnime?" -ClearAnime":"")+(removeComponents?" -RemoveComponents":"");
            string error="";
            using(var p=Process.Start(info)){
                var err=p.StandardError.ReadToEndAsync();var output=p.StandardOutput.ReadToEndAsync();
                await Task.Run(delegate{p.WaitForExit();});
                error=(await err).Trim();string extra=(await output).Trim();if(error.Length==0&&p.ExitCode!=0)error=extra;
                if(p.ExitCode!=0)throw new InvalidOperationException(error.Length>0?error:"卸载未完成，可能有程序或组件仍占用文件。");
            }
            if(Setup.Registered()!=null||File.Exists(Path.Combine(registered,".miku-owned-v1")))
                throw new InvalidOperationException("卸载未完成，安装记录仍存在。");
            uninstalled=true;uninstallProgress.Visible=false;
            Finish("卸载","已移除米库追番及程序数据。\r\n\r\n"+(clearAnime?"已清空番剧目录。":"未清空番剧目录。")+"\r\n"+
                (removeComponents?"已执行组件卸载流程。":"未卸载独立组件。")+"\r\n\r\n程序目录\r\n"+registered);
            note.ForeColor=Color.FromArgb(0,128,84);
            note.Text=Directory.Exists(registered)?"程序目录仍有文件，请按需检查。":"";
            next.Text="关闭";cancel.Visible=false;CancelButton=next;next.Focus();return;
        }catch(Exception error){
            uninstallProgress.Visible=false;title.Text="卸载未完成";note.ForeColor=Color.Firebrick;
            note.Text=error.Message.Length>60?error.Message.Substring(0,Math.Min(140,error.Message.Length)):error.Message;
            next.Text="重试卸载";next.Enabled=true;cancel.Enabled=true;cancel.Focus();
        }finally{
            busy=false;back.Enabled=false;
        }
    }
    void ShowPage(int n){
        page=n;
        for(int i=0;i<3;i++){
            pages[i].Visible=i==n;steps[i].BackColor=i==n?teal:Color.Transparent;
            steps[i].ForeColor=i==n?Color.White:i<n?teal:muted;
        }
        bool update=registered!=null;
        uninstall.Visible=update&&n==0&&File.Exists(Path.Combine(registered,"Uninstall.ps1"));
        back.Visible=n>0;next.Text=n==2?(update?"保留数据更新":"安装"):"下一步";
        title.Text=update?new[]{"更新米库追番","选择组件","确认更新"}[n]:new[]{"安装位置","选择组件","确认安装"}[n];
        note.ForeColor=muted;
        note.Text=n==0?(update?"更新保留追番、设置、下载进度和番剧文件。":"仅为当前用户安装。"):
                n==1?"已安装的组件会保留，无需重复选择。":update?"保留追番、设置、下载进度和番剧文件。":"仅为当前用户安装。";
        if(n==2){
            place.Text=Setup.Target;library.Text=Setup.AnimeTarget;
            programLabel.Text="程序目录    "+Space(Setup.Target);
            mediaLabel.Text="下载目录    "+Space(Setup.AnimeTarget);
            var items=new List<string>{"米库追番","内置 qBittorrent"};
            if(player.Checked)items.Add("PotPlayer");if(vlc.Checked)items.Add("VLC");
            if(thunder.Checked)items.Add("迅雷");if(comet.Checked)items.Add("比特彗星");
            string desk=desktop.Checked?"创建桌面快捷方式":"不创建桌面快捷方式";
            string auto=startup.Checked?"登录后继续下载":"不随系统启动";
            if(!desktop.Enabled)desk=Setup.MatchesShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Setup.Product+".lnk"),false)
                ?"保留当前程序的桌面快捷方式":"桌面同名项与本次安装不符，保留原文件";
            if(!startup.Enabled)auto=Setup.MatchesShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Setup.Product+".lnk"),true)
                ?"保留当前程序的登录启动项":"同名启动项与本次安装不符，请检查登录启动设置";
            summary.Text=String.Join("、",items)+(installed.Count>0?"\r\n保留已安装组件："+String.Join("、",installed):"")+"\r\n"+desk+"\r\n"+auto;
            if(!String.Equals(Setup.Target,Setup.DefaultTarget,StringComparison.OrdinalIgnoreCase)&&
               File.Exists(Path.Combine(Setup.DefaultTarget,"state.json"))&&!File.Exists(Path.Combine(Setup.Target,"state.json")))
                note.Text="新目录不迁移订阅和进度，请核对原快捷方式。";
        }
    }
    async void Advance(object sender,EventArgs e){
        if(busy)return;
        if(uninstalled){Close();return;}
        if(uninstallMode){await RunUninstall();return;}
        if(done){
            try{Process.Start(new ProcessStartInfo(Path.Combine(Setup.Target,Setup.AppFile)){WorkingDirectory=Setup.Target,UseShellExecute=false});Close();}
            catch{note.Text="请从安装目录打开米库追番。";}return;
        }
        try{
            if(page==0){
                string target=Setup.CheckPath(path.Text);
                string anime=Setup.CheckAnimePath(animePath.Text);
                Setup.CheckSeparate(target,anime);
                Setup.Target=target;Setup.AnimeTarget=anime;ShowPage(1);return;
            }
            if(page==1){ShowPage(2);return;}
            if(registered!=null){
                foreach(var process in Process.GetProcessesByName("MikuBangumi")){
                    using(process){
                        try{
                            if(!String.Equals(process.MainModule.FileName,Path.Combine(registered,Setup.AppFile),StringComparison.OrdinalIgnoreCase))continue;
                            note.ForeColor=Color.Firebrick;note.Text="请右键悬浮窗或托盘，退出米库追番后再更新。";return;
                        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                    }
                }
            }
            bool desk=desktop.Checked,auto=startup.Checked,pot=player.Checked,installVlc=vlc.Checked,t=thunder.Checked,c=comet.Checked;
            busy=true;back.Enabled=next.Enabled=cancel.Enabled=false;bt.Visible=false;progress.Visible=true;
            title.Text=registered!=null?"正在更新":"正在安装";note.Text="正在校验并安装主程序…";
            var p=new Progress<int>(delegate(int v){if(busy)progress.Value=v*8/10;});
            await Task.Run(delegate{Setup.Unpack(true,p,desk,auto);});
            note.Text="正在安装选装组件，请按各组件提示完成安装。";
            var warnings=await Task.Run(delegate{return Setup.Optional(pot,installVlc,t,c);});
            done=true;progress.Value=100;
            Finish(registered!=null?"更新":"安装",(registered!=null?"已更新米库追番，保留追番、设置、下载进度和番剧文件。":"已安装米库追番和内置 qBittorrent。")+
                "\r\n\r\n程序目录\r\n"+Setup.Target+"\r\n\r\n下载目录\r\n"+Setup.AnimeTarget);
            note.ForeColor=Color.FromArgb(0,128,84);
            note.Text=warnings.Count==0?"可以开始追番了。":"未安装："+String.Join("、",warnings)+"。可稍后单独安装。";
            next.Text="打开米库追番";cancel.Text="关闭";
        }catch(Exception error){
            if(busy){progress.Visible=false;bt.Visible=true;title.Text=registered!=null?"更新未完成":"安装未完成";next.Text="重试";}
            note.ForeColor=Color.Firebrick;
            note.Text=error is IOException||error is InvalidDataException?error.Message:"请检查目录权限、文件占用或网络连接。";
        }finally{busy=false;back.Enabled=next.Enabled=cancel.Enabled=true;}
    }
}
