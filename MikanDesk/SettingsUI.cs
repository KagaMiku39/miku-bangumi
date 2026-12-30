partial class Desk {
    enum SettingsPage { General, Downloads, Network, Extensions }
    void Settings()=>Settings(SettingsPage.General);
    void ConfigureMode()=>Settings(SettingsPage.Downloads);

    // The four pages edit one draft. Changing a tab never applies settings.
    void Settings(SettingsPage start,Form? owner=null){
        using var f=Dialog("设置",650,370);
        var tabs=Put(f,new ChoiceBar("设置分类",(int)start,"常规","下载","网络","扩展"),24,16,602,37);
        tabs.Primary(strong,["\uE713","\uE896","\uE774","\uE74C"]);
        Put(f,new Panel{BackColor=Glass.Mix(soft,muted,.24f)},24,59,602,1);
        Panel PageBody(string name)=>Put(f,new Panel{BackColor=paper,ForeColor=ink,AccessibleName=name},0,65,650,244);
        var general=PageBody("常规");
        var downloads=PageBody("下载");
        var extensions=PageBody("扩展");
        var network=PageBody("网络");
        Panel[] pages=[general,downloads,network,extensions];
        void ShowPage(){
            var selected=pages[tabs.SelectedIndex];
            selected.Visible=true;
            selected.BringToFront();
            foreach(var page in pages)if(page!=selected)page.Visible=false;
        }
        tabs.SelectedIndexChanged+=(_,_)=>ShowPage();
        ShowPage();

        var startup=Put(general,new SwitchBox{Text="开机自启并继续下载",Enabled=!testing},24,9,292,34);
        try{startup.Checked=!testing&&LoginShortcut.Enabled();}
        catch{startup.Enabled=false;}
        bool original=startup.Checked;
        if(!startup.Enabled&&!testing)startup.Text="无法读取启动项";
        var player=Put(general,new ChoiceBar("播放器",prefs.Player=="VLC"?1:prefs.Player=="System"?2:0,"PotPlayer","VLC","系统默认"),324,8,302,36);
        Say(general,"默认下载器",24,59,290,32,true);
        Action? updateSave=null;
        var engine=EngineButtons(general,98,600,prefs.Engine=="Thunder"?1:prefs.Engine=="BitComet"?2:0,_=>updateSave?.Invoke());
        int originalEngine=engine();
        Say(general,"下载目录",24,154,290,30,true);
        var downloadFrame=Put(general,new Panel{BackColor=soft},24,191,492,36);
        var download=Put(downloadFrame,new TextBox{Text=Host.Root,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink},10,7,472,22);
        Command(general,"选择…",526,191,100,()=>{if(PickDownloadFolder(f,out string chosen))download.Text=chosen;});
        Command(general,"管理下载器",482,54,144,()=>tabs.SelectedIndex=(int)SettingsPage.Extensions).Quiet=true;

        var slots=Number(downloads,24,"同时下载（集）",1,12,1,config.FastJobs);
        var limit=Number(downloads,229,"限速档（KiB/s）",128,16384,128,config.QuietKiB);
        var idle=Number(downloads,434,"空闲判定（分钟）",1,60,1,config.IdleMinutes);
        var recent=Put(downloads,new SwitchBox{Text="新集优先",Checked=config.RecentFirst},24,92,184,34);
        var boost=Put(downloads,new SwitchBox{Text="空闲提速",Checked=config.IdleBoost},229,92,180,34);
        var notices=Put(downloads,new SwitchBox{Text="桌面通知",Checked=prefs.DesktopNotices},434,92,192,34);
        int[] floors=[2,3,5];
        var threshold=Say(downloads,"换源阈值",24,143,145,36,true);
        var floor=Put(downloads,new ChoiceBar("换源阈值",Array.IndexOf(floors,prefs.SimplifiedFloor),"2 MiB/s","3 MiB/s","5 MiB/s"),177,143,449,36);
        var autoSwitch=Put(downloads,new SwitchBox{Text="自动换源",Checked=prefs.AutoSwitchWeakSource},24,198,183,34);
        var adaptive=Put(downloads,new SwitchBox{Text="动态并发",Checked=config.Adaptive},229,198,177,34);
        var bilingual=Put(downloads,new SwitchBox{Text="升级简日双语",Checked=prefs.UpgradeBilingual},434,198,192,34);
        var tips=new ToolTip{AutoPopDelay=20000};
        f.Disposed+=(_,_)=>tips.Dispose();
        tips.SetToolTip(notices,"仅新集与双语升级成功时静音显示，几秒后自动消失。关闭后仍可查看追番动态");

        var stagedPaths=new Dictionary<ExternalKind,string>();
        var clientInfo=new List<Control>();
        void ClientButton(ExternalKind kind,int x,int y){
            var name=Say(extensions,External.Name(kind),24,y,125,36,true);
            var path=Say(extensions,"",156,y,466,36);
            clientInfo.Add(name);clientInfo.Add(path);
            path.VisibleChanged+=(_,_)=>{
                if(path.Visible&&path.Text.Length==0)path.Text=External.Find(kind)??"未检测到";
            };
            string title=External.Name(kind)+"路径";
            SoftButton pick=null!;
            pick=Command(extensions,title+"…",x,6,294,()=>{
                using var dlg=new OpenFileDialog{Title="选择"+External.Name(kind),Filter="程序 (*.exe)|*.exe"};
                if(dlg.ShowDialog(f)!=DialogResult.OK)return;
                if(!External.Client(kind,dlg.FileName)){MessageBox.Show(f,"请选择已安装的"+External.Name(kind)+"程序。");return;}
                path.Text=stagedPaths[kind]=dlg.FileName;
                pick.Text="✓  "+title;
                updateSave?.Invoke();
            });
        }
        ClientButton(ExternalKind.Thunder,24,112);
        ClientButton(ExternalKind.BitComet,332,169);

        var originalSource=(prefs.MikanEnabled,prefs.CalendarSource,prefs.Mirror);
        bool bind=false,unbound=false;
        var enable=Put(extensions,new SwitchBox{Text="启用蜜柑扩展",Checked=prefs.MikanEnabled},24,58,272,34);
        var manual=Put(extensions,new SwitchBox{Text="蜜柑先选集",Checked=prefs.ManualNew},332,58,208,34);
        tips.SetToolTip(manual,"仅在启用蜜柑扩展时显示；关闭扩展时保留原设置");
        var sourceLabel=Say(extensions,"新番表来源",24,103,150,36,true);
        var calendar=Put(extensions,new ChoiceBar("新番表来源",prefs.CalendarSource=="mikan"?1:0,"yuc.wiki","蜜柑"),177,103,449,36);
        var binding=Say(extensions,"个人 RSS 订阅",24,154,143,36,true);
        var restore=Command(extensions,"恢复追踪",245,198,116,RestoreTracking);
        var unbind=Command(extensions,"取消绑定",368,198,118,()=>{
            if(!File.Exists(SecretFile))return;
            if(MessageBox.Show(f,"取消本机绑定？\n\n保留蜜柑订阅、番剧和下载。","取消绑定",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{File.Delete(SecretFile);unbound=true;f.DialogResult=DialogResult.OK;f.Close();}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){MessageBox.Show(f,"取消绑定失败："+ex.Message);}
        });
        var openMikan=Command(extensions,"打开蜜柑",506,198,120,()=>Open(site));
        foreach(var b in new[]{restore,unbind,openMikan})b.Quiet=true;
        var frame=Put(extensions,new Panel{BackColor=soft},177,153,449,38);
        var source=Put(frame,new TextBox{UseSystemPasswordChar=true,PlaceholderText=Linked?"粘贴新链接以更换订阅":"粘贴个人 RSS 链接",BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink},10,8,429,24);
        frame.Click+=(_,_)=>source.Focus();
        var mirror=Put(extensions,new SwitchBox{Text="备用站（共享令牌）",Checked=prefs.Mirror},24,198,220,36);
        bool canSave=!busy&&!working;
        var strictToggle=NetworkPage(network);
        Command(f,"取消",354,314,112,f.Close).PrimaryAction=false;
        var apply=Command(f,"保存",478,314,148,()=>{
            bool strict=strictToggle.Checked;
            if(strict!=prefs.StrictPause&&source.Text.Trim()!=""){MessageBox.Show(f,"请分开保存绑定与网络策略。");return;}
            if(player.SelectedIndex==1&&Host.FindVlc()==null){
                tabs.SelectedIndex=0;MessageBox.Show(f,"未找到 VLC，请先安装或选用系统默认播放器。");return;
            }
            bool extension=enable.Checked;
            string url=extension?source.Text.Trim():"";
            if(autoSwitch.Checked&&!prefs.AutoSwitchWeakSource&&MessageBox.Show(f,
                "追番、选集、全集和计划下载持续卡顿时，每集最多试 3 个不同来源，间隔至少 5 分钟。\n保留原任务和文件，新旧任务可能同时下载并占用额外空间。\n\n开启自动换源？",
                "自动换源（实验）",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                tabs.SelectedIndex=(int)SettingsPage.Downloads;autoSwitch.Checked=false;return;
            }
            if(url!=""&&!Feed.Personal(url)){tabs.SelectedIndex=(int)SettingsPage.Extensions;MessageBox.Show(f,"请粘贴含 MyBangumi 和 token 的个人 RSS 链接。");return;}
            var newEngine=engine() switch{1=>"Thunder",2=>"BitComet",_=>"Default"};
            if(engine()>0&&newEngine!=prefs.Engine){
                var kind=(ExternalKind)(engine()-1);
                if(!stagedPaths.ContainsKey(kind)&&!External.Installed(kind)){
                    tabs.SelectedIndex=(int)SettingsPage.Extensions;
                    MessageBox.Show(f,"请选择"+External.Name(kind)+"的程序路径。");return;
                }
            }
            if(engine()==1&&prefs.Engine!="Thunder"&&MessageBox.Show(f,"迅雷可能需要逐集确认，设为默认？","迅雷扩展",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(startup.Checked!=original){
                try{LoginShortcut.SetEnabled(startup.Checked);}
                catch(Exception ex){MessageBox.Show(f,ex.Message,"启动设置未保存");return;}
            }
            if(!String.Equals(Path.TrimEndingDirectorySeparator(download.Text),Path.TrimEndingDirectorySeparator(Host.Root),StringComparison.OrdinalIgnoreCase)){
                try{Host.SetRoot(download.Text);}
                catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException){MessageBox.Show(f,"下载目录未保存："+ex.Message);return;}
            }
            try{foreach(var (kind,path) in stagedPaths)External.SetPath(kind,path);}
            catch(Exception ex)when(ex is ArgumentException or IOException or UnauthorizedAccessException){
                tabs.SelectedIndex=(int)SettingsPage.Extensions;MessageBox.Show(f,ex.Message,"下载器路径未保存");return;
            }
            prefs.Player=player.SelectedIndex switch{1=>"VLC",2=>"System",_=>"PotPlayer"};
            prefs.Engine=newEngine;
            prefs.MikanEnabled=extension;Covers.MikanEnabled=extension;
            prefs.ManualNew=manual.Checked;prefs.Mirror=mirror.Checked;Feed.PreferMirror=extension&&prefs.Mirror;
            prefs.CalendarSource=calendar.SelectedIndex==1?"mikan":"yuc";
            bool previous=prefs.AutoSwitchWeakSource;
            int previousFloor=prefs.SimplifiedFloor;
            prefs.SimplifiedFloor=floors[floor.SelectedIndex];
            prefs.UpgradeBilingual=bilingual.Checked;
            prefs.AutoSwitchWeakSource=autoSwitch.Checked;
            bool priorNotices=prefs.DesktopNotices;
            prefs.DesktopNotices=notices.Checked;
            try{prefs.Save();}catch{
                prefs.DesktopNotices=priorNotices;prefs.AutoSwitchWeakSource=previous;prefs.SimplifiedFloor=previousFloor;
                // A rejected write must leave the page showing what is still stored.
                notices.Checked=priorNotices;SyncNoticeSwitch();throw;
            }
            SyncNoticeSwitch();
            if(previous!=autoSwitch.Checked)ResetSwitchWatch();
            var mode=new ModeConfig(config.Choice,idle(),limit(),slots(),recent.Checked,boost.Checked,adaptive.Checked);
            if(mode!=config)Change(mode);
            if(url!=""){rss.Text=url;bind=true;}
            f.DialogResult=DialogResult.OK;
        },true);
        void ExtensionChanged(){
            bool on=enable.Checked;
            manual.Visible=on;
            foreach(var c in new Control[]{sourceLabel,calendar,binding,openMikan,frame,mirror})c.Visible=on;
            restore.Visible=on&&prefs.MikanEnabled;
            unbind.Visible=on&&File.Exists(SecretFile);
            foreach(var label in clientInfo)label.Visible=!on;
            apply.Text=!canSave?"处理中…":on&&source.Text.Trim()!=""?"绑定并保存":"保存";
        }
        apply.PrimaryAction=true;
        // Track editable values across all four pages, excluding navigation and live status.
        var changed=new List<Func<bool>>();
        updateSave=()=>apply.Enabled=canSave&&(engine()!=originalEngine||stagedPaths.Count!=0||changed.Any(test=>test()));
        void Track(Control parent){
            foreach(Control c in parent.Controls){
                if(c is SwitchBox box){
                    bool initial=box.Checked;
                    changed.Add(()=>box.Checked!=initial);
                    box.CheckedChanged+=(_,_)=>updateSave();
                }else if(c is ChoiceBar choices){
                    int initial=choices.SelectedIndex;
                    changed.Add(()=>choices.SelectedIndex!=initial);
                    choices.SelectedIndexChanged+=(_,_)=>updateSave();
                }else if(c is TextBox text){
                    string initial=text.Text;
                    changed.Add(()=>text.Text!=initial);
                    text.TextChanged+=(_,_)=>updateSave();
                }else if(c is Panel)Track(c);
            }
        }
        foreach(var page in pages)Track(page);
        updateSave();
        enable.CheckedChanged+=(_,_)=>ExtensionChanged();
        source.TextChanged+=(_,_)=>ExtensionChanged();
        ExtensionChanged();
        ScaleDialog(f);
        ResetSwitchWatch();
        bool old=working;working=true;
        try{if(f.ShowDialog(owner??this)!=DialogResult.OK)return;}finally{working=old;}
        bool policyChanged=!unbound&&strictToggle.Checked!=prefs.StrictPause;
        if(policyChanged)SetStrictPause(strictToggle.Checked);
        if(!prefs.MikanEnabled){seasonLoad?.Cancel();rss.Clear();readingSchedule=false;scheduleError="";}
        if(originalSource!=(prefs.MikanEnabled,prefs.CalendarSource,prefs.Mirror)){
            calendarStarted=true;
            _=reloadCalendar!(null);
        }
        UpdateHead();
        if(unbound){rss.Clear();UpdateHead();next=DateTime.MinValue;Render();status.Text="已取消本机订阅绑定。";}
        else if(bind)_=Run(true);else{Render();if(!policyChanged)status.Text="已保存";}
    }

    static Func<int> Number(Control page,int x,string label,int min,int max,int step,int initial){
        Say(page,label,x,2,192,30,true);
        var value=Put(page,new Panel{BackColor=soft},x+43,38,106,36);
        var editor=Put(value,new TextBox{AccessibleName=label,Text=initial.ToString(),TextAlign=HorizontalAlignment.Center,
            MaxLength=5,BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink},4,7,98,23);
        int Read()=>int.TryParse(editor.Text,out int parsed)?Math.Clamp(parsed,min,max):initial;
        void AdjustBy(int delta)=>editor.Text=Math.Clamp(Read()+delta,min,max).ToString();
        var minus=Command(page,"−",x,38,37,()=>AdjustBy(-step));
        var plus=Command(page,"+",x+155,38,37,()=>AdjustBy(step));
        minus.AccessibleName="减少"+label;
        plus.AccessibleName="增加"+label;
        editor.KeyPress+=(_,e)=>e.Handled=!char.IsControl(e.KeyChar)&&!char.IsAsciiDigit(e.KeyChar);
        editor.KeyDown+=(_,e)=>{
            if(e.KeyCode is Keys.Up or Keys.Down){
                AdjustBy(e.KeyCode==Keys.Up?step:-step);e.SuppressKeyPress=true;
            }
        };
        editor.Leave+=(_,_)=>AdjustBy(0);
        return Read;
    }
}
