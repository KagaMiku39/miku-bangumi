using System.Diagnostics;
using System.Text;
using System.Text.Json;
partial class Desk{
    static Form Dialog(string title,int w,int h){
        var f=new Sheet{Text=title,FormBorderStyle=FormBorderStyle.None,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,BackColor=paper,ForeColor=ink,Font=new Font("Microsoft YaHei UI",10),KeyPreview=true};
        f.SuspendLayout();f.ClientSize=new(w,h);
        f.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;f.Close();}};
        return f;
    }
    static T Put<T>(Control f,T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);f.Controls.Add(c);return c;
    }
    static Label Say(Control f,string text,int x,int y,int w,int h,bool bold=false)=>Put(f,new Label{Text=text,AutoEllipsis=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,ForeColor=bold?ink:muted,Font=new Font("Microsoft YaHei UI",bold?11:9,bold?FontStyle.Bold:FontStyle.Regular)},x,y,w,h);
    static SoftButton Command(Control f,string text,int x,int y,int w,Action action,bool primary=false){
        var b=Put(f,new SoftButton{Text=text,BackColor=primary?aqua:soft,ForeColor=primary?Color.White:ink},x,y,w,36);
        b.Click+=(_,_)=>action();return b;
    }
    static void ScaleDialog(Form f){
        if(f is Sheet sheet)sheet.Header();
        foreach(Control c in f.Controls){
            if(c is TextBox or ListView or ComboBox){c.BackColor=soft;c.ForeColor=ink;}
            if(c is ComboBox box)box.FlatStyle=FlatStyle.Flat;
            if(c is CheckBox check)check.ForeColor=ink;
        }
        f.AutoScaleDimensions=new(96,96);f.AutoScaleMode=AutoScaleMode.Dpi;f.ResumeLayout(true);
        f.Shown+=(_,_)=>{
            Glass.Material(f);
            if(f.FormBorderStyle==FormBorderStyle.Sizable){
                var area=Screen.FromControl(f).WorkingArea;
                f.Bounds=Rectangle.Intersect(area,f.Bounds) is var r&&r.Size==f.Size?f.Bounds:
                    new Rectangle(area.Left+Math.Max(0,(area.Width-f.Width)/2),area.Top+Math.Max(0,(area.Height-f.Height)/2),
                        Math.Min(f.Width,area.Width),Math.Min(f.Height,area.Height));
            }else Glass.Fit(f,f.ClientSize);
        };
    }
    static Func<int> EngineButtons(Form f,int y,int width,int selected,Action<int>? change=null){
        var buttons=new List<SoftButton>();
        string[] labels=["内置下载","迅雷","比特彗星"];
        void Choose(int index){
            selected=index;
            for(int n=0;n<buttons.Count;n++){
                buttons[n].BackColor=n==index?aqua:soft;
                buttons[n].ForeColor=n==index?Color.White:ink;
                buttons[n].Text=(n==index?"✓  ":"")+labels[n];
            }
            change?.Invoke(index);
        }
        int step=(width+9)/3;
        for(int i=0;i<3;i++){int id=i;buttons.Add(Command(f,labels[i],24+step*i,y,step-9,()=>Choose(id)));}
        Choose(selected);
        return ()=>selected;
    }
    void Settings()=>Settings(false);
    void Settings(bool openExtensions){
        HideTransientTips();
        bool extension=prefs.MikanEnabled;
        const int extraHeight=232;
        int footer=extension?536:304;
        using var f=Dialog("设置",650,footer+58);
        using var help=new ToolTip{ShowAlways=true,AutoPopDelay=15000};
        var originalSource=(extension,prefs.CalendarSource,prefs.Mirror);
        var binding=Say(f,"个人 RSS 订阅",24,290,320,32,true);
        bool bind=false,unbound=false;
        var unbind=Command(f,"取消绑定",370,290,128,()=>{
            if(!File.Exists("personal.bin"))return;
            if(MessageBox.Show(f,"取消本机订阅绑定？\n\n只删除本机保存的订阅链接，不会在蜜柑退订，也不会删除番剧、下载或设置。","取消绑定",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{File.Delete("personal.bin");unbound=true;f.DialogResult=DialogResult.OK;f.Close();}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){MessageBox.Show(f,"取消绑定失败："+ex.Message);}
        });
        unbind.Visible=Linked;
        var openMikan=Command(f,"打开蜜柑",506,290,120,()=>Open(site));
        var source=Put(f,new TextBox{UseSystemPasswordChar=true,PlaceholderText=Linked?"粘贴新链接以更换订阅":"粘贴个人 RSS 链接",BorderStyle=BorderStyle.None,Font=new Font("Microsoft YaHei UI",10)},36,347,574,25);
        var frame=Put(f,new Panel{BackColor=soft},24,338,600,40);
        frame.SizeChanged+=(_,_)=>{using var p=Glass.Round(frame.ClientRectangle,frame.LogicalToDeviceUnits(10));var old=frame.Region;frame.Region=new Region(p);old?.Dispose();};
        frame.Click+=(_,_)=>source.Focus();frame.SendToBack();
        var mirror=Put(f,new SwitchBox{Text="优先使用备用站 mikanime.tv（共享订阅令牌）",Checked=prefs.Mirror},24,390,600,30);
        var manual=Put(f,new SwitchBox{Text="新番先选集",Checked=prefs.ManualNew},24,490,165,30);
        var startup=Put(f,new SwitchBox{Text="开机自启并继续下载",Enabled=!testing},24,18,242,34);
        try{startup.Checked=!testing&&LoginShortcut.Enabled();}
        catch{startup.Enabled=false;}
        bool original=startup.Checked;
        if(!startup.Enabled&&!testing)startup.Text="无法读取启动项";
        help.SetToolTip(startup,"登录 Windows 后继续下载，单独暂停的任务除外。");
        Say(f,"默认下载器",24,66,290,30,true);
        var engine=EngineButtons(f,102,600,prefs.Engine=="Thunder"?1:prefs.Engine=="BitComet"?2:0);
        Say(f,"下载目录",24,156,290,27,true);
        var downloadFrame=Put(f,new Panel{BackColor=soft},24,188,492,36);
        var download=Put(downloadFrame,new TextBox{Text=Host.Root,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink},10,7,472,22);
        Command(f,"选择…",526,188,100,()=>{if(PickDownloadFolder(f,out string chosen))download.Text=chosen;});
        void Browse(ExternalKind k){
            using var dlg=new OpenFileDialog{Title="选择"+External.Name(k),Filter="程序 (*.exe)|*.exe"};
            if(dlg.ShowDialog(f)!=DialogResult.OK)return;
            try{External.SetPath(k,dlg.FileName);}catch{MessageBox.Show(f,"请选择对应的客户端。");}
        }
        var more=new TrayStrip();
        more.Items.Add("添加下载（磁力链接）…",null,(_,_)=>AddDownloadDialog());
        more.Items.Add(new ToolStripSeparator());
        more.Items.Add("选择迅雷路径",null,(_,_)=>Browse(ExternalKind.Thunder));
        more.Items.Add("选择比特彗星路径",null,(_,_)=>Browse(ExternalKind.BitComet));
        more.Items.Add("内置下载管理",null,(_,_)=>Downloader.Launch(Downloader.Exe));
        var restore=more.Items.Add("恢复追踪",null,(_,_)=>RestoreTracking());
        var sourceLabel=Say(f,"新番表来源",24,435,155,35,true);
        int calendarSource=prefs.CalendarSource=="mikan"?1:0;
        var sourceButtons=new List<SoftButton>();
        void StyleSource(){for(int i=0;i<sourceButtons.Count;i++){sourceButtons[i].BackColor=i==calendarSource?aqua:soft;sourceButtons[i].ForeColor=i==calendarSource?Color.White:ink;}}
        string[] sourceNames={"yuc.wiki","蜜柑"};
        for(int i=0;i<2;i++){int pick=i;var sb=Command(f,sourceNames[i],184+222*i,435,216,()=>{calendarSource=pick;StyleSource();});sourceButtons.Add(sb);}
        StyleSource();
        SoftButton apply=null!;
        Control[] footerButtons=[];
        bool expanded=extension;
        void ExtensionChanged(){
            bool on=extension;
            restore.Available=on&&prefs.MikanEnabled;
            binding.Visible=on;
            apply.Text=on&&source.Text.Trim()!=""?"绑定订阅":"保存";
            if(expanded!=on){
                expanded=on;
                f.SuspendLayout();
                int delta=f.LogicalToDeviceUnits(on?extraHeight:-extraHeight);
                f.AutoScroll=false;
                foreach(var button in footerButtons)button.Top+=delta;
                int height=apply.Bottom+f.LogicalToDeviceUnits(22);
                f.ClientSize=new Size(f.LogicalToDeviceUnits(650),height);
                f.ResumeLayout(true);
                var area=Screen.FromControl(this).WorkingArea;
                f.Location=new Point(Math.Clamp(Left+(Width-f.Width)/2,area.Left,Math.Max(area.Left,area.Right-f.Width)),
                    Math.Clamp(Top+(Height-f.Height)/2,area.Top,Math.Max(area.Top,area.Bottom-f.Height)));
                Glass.Fit(f,f.ClientSize);
            }
            openMikan.Visible=source.Visible=frame.Visible=mirror.Visible=manual.Visible=sourceLabel.Visible=on;
            unbind.Visible=on&&File.Exists(SecretFile);
            foreach(var b in sourceButtons)b.Visible=on;
        }
        int[] floors=[2,3,5];
        var threshold=Say(f,"简中保留速度",24,246,155,36,true);
        var floor=Put(f,new ChoiceBar("简中保留速度",Array.IndexOf(floors,prefs.SimplifiedFloor),"2 MiB/s","3 MiB/s","5 MiB/s"),184,246,440,36);
        const string rule="单集近 30 秒均速达标就保留简中。低于门槛时，双语须快 50%，繁中须快一倍，且都须快至少 1 MiB/s。";
        help.SetToolTip(threshold,rule);
        foreach(Control button in floor.Controls)help.SetToolTip(button,rule);
        var extra=Command(f,"更多选项",174,footer,122,()=>more.Show(Cursor.Position));
        var autoSwitch=Put(f,new SwitchBox{Text="自动换源（实验）",Checked=prefs.AutoSwitchWeakSource},316,18,310,34);
        help.SetToolTip(autoSwitch,"自动追番连续 120 秒未收到数据时尝试换源，每集一次。");
        f.Disposed+=(_,_)=>more.Dispose();
        apply=Command(f,"保存",450,footer,174,()=>{
            string url=extension?source.Text.Trim():"";
            if(autoSwitch.Checked&&!prefs.AutoSwitchWeakSource&&MessageBox.Show(f,
                "仅直接追番的自动任务连续活跃 120 秒且始终零字节时尝试换源，每集最多一次。\n新旧任务可能同时下载并额外占用磁盘。保留旧任务和文件，不自动删除。异常时需手动检查内置下载器。\n\n确认开启？",
                "实验功能风险确认",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                autoSwitch.Checked=false;return;
            }
            if(url!=""&&!Feed.Personal(url)){MessageBox.Show(f,"请粘贴蜜柑个人 RSS 链接，需含 MyBangumi 和 token。");return;}
            if(engine()>0&&!External.Installed((ExternalKind)(engine()-1))){MessageBox.Show(f,"未检测到所选扩展，请先安装或定位客户端。");return;}
            if(engine()==1&&prefs.Engine!="Thunder"&&MessageBox.Show(f,"迅雷可能需要逐集确认，设为默认？","迅雷扩展",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(startup.Checked!=original){
                try{LoginShortcut.SetEnabled(startup.Checked);}
                catch(Exception ex){MessageBox.Show(f,ex.Message,"启动设置未保存");return;}
            }
            if(!String.Equals(Path.TrimEndingDirectorySeparator(download.Text),Path.TrimEndingDirectorySeparator(Host.Root),StringComparison.OrdinalIgnoreCase)){
                try{Host.SetRoot(download.Text);}
                catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException){MessageBox.Show(f,"下载目录未保存："+ex.Message);return;}
            }
            prefs.Engine=engine() switch{1=>"Thunder",2=>"BitComet",_=>"Default"};
            prefs.MikanEnabled=extension;Covers.MikanEnabled=extension;
            prefs.ManualNew=manual.Checked;prefs.Mirror=mirror.Checked;Feed.PreferMirror=extension&&prefs.Mirror;
            prefs.CalendarSource=calendarSource==1?"mikan":"yuc";
            bool previous=prefs.AutoSwitchWeakSource;
            int previousFloor=prefs.SimplifiedFloor;
            prefs.SimplifiedFloor=floors[floor.SelectedIndex];
            prefs.AutoSwitchWeakSource=autoSwitch.Checked;
            try{prefs.Save();}catch{prefs.AutoSwitchWeakSource=previous;prefs.SimplifiedFloor=previousFloor;throw;}
            if(previous!=autoSwitch.Checked)ResetSwitchWatch();
            if(url!=""){rss.Text=url;bind=true;}
            f.DialogResult=DialogResult.OK;
        },true);
        source.TextChanged+=(_,_)=>ExtensionChanged();
        var extensions=Command(f,"扩展管理…",24,footer,138,()=>{
            using var manager=Dialog("扩展管理",430,148);
            var enable=Put(manager,new SwitchBox{Text="启用蜜柑扩展",Checked=extension},24,18,360,32);
            Say(manager,"关闭后保留绑定。",24,53,382,28);
            Command(manager,"取消",178,90,106,manager.Close);
            Command(manager,"确定",296,90,110,()=>manager.DialogResult=DialogResult.OK,true);
            ScaleDialog(manager);
            if(manager.ShowDialog(f)==DialogResult.OK){extension=enable.Checked;ExtensionChanged();}
        });
        if(openExtensions)f.Shown+=(_,_)=>f.BeginInvoke(extensions.PerformClick);
        var cancel=Command(f,"取消",322,footer,112,f.Close);
        footerButtons=[apply,extensions,extra,cancel];
        ExtensionChanged();
        source.Enabled=apply.Enabled=!busy&&!working;
        if(busy||working){autoSwitch.Enabled=false;apply.Text="处理中…";}
        ScaleDialog(f);
        ResetSwitchWatch();
        bool old=working;working=true;
        try{if(f.ShowDialog(this)!=DialogResult.OK)return;}finally{working=old;}
        if(!prefs.MikanEnabled){seasonLoad?.Cancel();rss.Clear();readingSchedule=false;scheduleError="";}
        if(originalSource!=(prefs.MikanEnabled,prefs.CalendarSource,prefs.Mirror)){
            calendarStarted=true;
            _=reloadCalendar!(null);
        }
        UpdateHead();
        if(unbound){rss.Clear();UpdateHead();next=DateTime.MinValue;Render();status.Text="已取消本机订阅绑定。";}
        else if(bind)_=Run(true);else{Render();status.Text="已保存";}
    }
    void RestoreTracking(){
        if(state.Blocked.Count==0){MessageBox.Show("暂无已停止追踪的番剧。");return;}
        using var d=Dialog("恢复本地追踪",365,220);
        var ids=state.Blocked.ToArray();
        var c=Put(d,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,24,430,31);
        foreach(var id in ids)c.Items.Add(prefs.Unsubscribed.GetValueOrDefault(id)??id);
        c.SelectedIndex=0;
        Say(d,"请先在蜜柑重新订阅，恢复后将从下一轮检查开始识别。\n本操作不会自动还原回收站中的文件。",24,68,430,56);
        Command(d,"恢复追踪",312,154,140,()=>{var id=ids[c.SelectedIndex];state.Blocked.Remove(id);prefs.Unsubscribed.Remove(id);state.Save();prefs.Save();d.Close();},true);
        ScaleDialog(d);d.ShowDialog();
    }
    void OpenSelection(bool play,bool whole=false){
        var ids=library?(whole||picked.Count==0?shelf.Controls.OfType<Poster>().Select(p=>p.Id).ToArray():picked.ToArray())
            :Selected().Select(j=>IdOf(j.Key)).Distinct().ToArray();
        if(!library&&ids.Length==0)ids=Shows().Keys.ToArray();
        if(ids.Length==0){status.Text="当前没有可选番剧";return;}
        var eps=Episodes().Where(e=>ids.Contains(e.Id)&&!state.Blocked.Contains(e.Id)&&(play||e.Job?.Local!=true)).OrderBy(e=>e.Name).ThenBy(e=>e.Number).ToList();
        var waitingDirect=ids.Where(id=>DirectStore.All.ContainsKey(id)&&!Episodes().Any(e=>e.Id==id)).ToArray();
        if(waitingDirect.Length>0&&waitingDirect.Length==ids.Length){
            if(Paused){status.Text="下载已暂停，请先继续下载。";return;}
            status.Text=play?"正在获取当前最新集…":"正在检索当前可下载的集数…";
            _=DownloadDirectAvailable(ids,!play&&whole);
            return;
        }
        if(eps.Count==0){
            status.Text=ids.Length==1&&DirectStore.All.TryGetValue(ids[0],out var waiting)
                ?$"已追《{waiting.Title}》· 正在等待订阅后的新集，发布后会自动下载。"
                :!play&&Episodes().Any(e=>ids.Contains(e.Id)&&e.Job?.Local==true)
                    ?"本地已下载的番剧不在选集下载中，点击封面即可播放。"
                    :"暂无可选剧集，请先追番并检查更新。";return;
        }
        if(working)return;
        if(!play&&busy){status.Text="正在同步，结束后可选择下载。播放不受影响。";return;}
        if(play&&ids.Length==1){Playback(eps);return;}
        bool wasWorking=working;working=true;
        try{SelectEpisodes(play,whole,ids,eps);}finally{working=wasWorking;}
    }
    void SelectEpisodes(bool play,bool whole,string[] ids,List<Episode> eps){
        using var f=Dialog(play?"播放":"选集下载",780,play?508:548);
        Say(f,ids.Length==1?eps[0].Name:$"共 {ids.Length} 部番剧  ·  {eps.Count} 集",23,14,520,35,true);
        var tally=Say(f,"",551,14,210,35);
        var list=Put(f,new QueueList{OwnerDraw=false,View=View.Details,FullRowSelect=true,MultiSelect=play,HideSelection=false,CheckBoxes=!play,ShowItemToolTips=true,BorderStyle=BorderStyle.FixedSingle},24,63,732,338);
        list.Columns.Add("番剧",240);list.Columns.Add("集数",64);list.Columns.Add("进度",112);list.Columns.Add("发布版本",285);
        string Status(Episode e)=>e.Job?.Local==true?"已下载":state.ExternalJobs.ContainsKey(e.Hash)?"已交给扩展":tasks.TryGetValue(e.Hash,out var t)?t.progress>=1?"可播放":t.state=="stoppedDL"?"已暂停":t.state=="queuedDL"?"排队中":$"{t.progress:P1}":e.Job==null?"待选择":"待检查";
        foreach(var e in eps){
            bool on=e.Job==null?whole||prefs.Requested.Contains(e.Key):
                state.ExternalJobs.ContainsKey(e.Hash)||tasks.TryGetValue(e.Hash,out var t)&&(t.progress>=1||!Stopped(t))||prefs.Resume.Contains(e.Hash)||whole&&!Paused;
            list.Items.Add(new ListViewItem(new[]{e.Name,e.Number.ToString("00"),Status(e),e.Title}){Tag=e,Checked=on,ToolTipText=e.Title});
        }
        var rules=eps.GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>new EpisodeRule(g.Max(x=>x.Number),prefs.LatestOnly.Contains(g.Key),prefs.Follow(g.Key)));
        bool Locked(Episode e)=>e.Job!=null?(Paused||rules[e.Id].Latest):rules[e.Id].Latest&&e.Number<rules[e.Id].Last;
        bool batch=false;
        void Count(){if(!batch)tally.Text=play?"双击已完成的剧集播放":$"已勾选 {list.CheckedItems.Count} / {eps.Count} 集";}
        void Mark(bool value){
            batch=true;list.BeginUpdate();
            foreach(ListViewItem row in list.Items)if(!Locked((Episode)row.Tag!))row.Checked=value;
            list.EndUpdate();batch=false;Count();
        }
        list.ItemCheck+=(_,e)=>{if(!batch&&Locked((Episode)list.Items[e.Index].Tag!))e.NewValue=e.CurrentValue;};
        if(!play)list.Pick=row=>{
            if(row?.Tag is not Episode ep)return;
            if(Locked(ep)){
                tally.Text=Paused&&ep.Job!=null?"已暂停 · 保留现有任务":"仅追最新集";
                return;
            }
            row.Checked=!row.Checked;
        };
        list.ItemChecked+=(_,_)=>Count();
        list.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.A){if(play){foreach(ListViewItem row in list.Items)row.Selected=true;}else Mark(true);e.SuppressKeyPress=true;}};
        Count();
        int bottom=play?450:490;
        // Scope changes only the rules being edited. Other titles keep their own values.
        if(play){
            void Pick(){if(list.SelectedItems.Count>0&&list.SelectedItems[0].Tag is Episode x){if(tasks.GetValueOrDefault(x.Hash)?.progress>=1){f.Tag=x;f.DialogResult=DialogResult.OK;}else MessageBox.Show(f,"这集还未下载完成。");}}
            list.DoubleClick+=(_,_)=>Pick();Command(f,"播放所选",598,450,157,Pick,true);
        }else{
            var scope=Put(f,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="追更设置适用番剧"},24,412,296,32);
            var groups=eps.DistinctBy(e=>e.Id).ToArray();
            bool multi=groups.Length>1;
            if(multi)scope.Items.Add($"全部 {groups.Length} 部 · 可切换单部");
            foreach(var e in groups)scope.Items.Add(e.Name);
            var latest=Put(f,new SwitchBox{Text="只追最新集"},338,408,185,36);
            var follow=Put(f,new SwitchBox{Text="自动追加后续新集"},536,408,220,36);
            var note=Say(f,"",24,448,732,31);
            string[] Scope()=>multi&&scope.SelectedIndex==0?rules.Keys.ToArray():[groups[scope.SelectedIndex-(multi?1:0)].Id];
            void RefreshRules(){
                var selection=Scope();
                CheckState Value(Func<EpisodeRule,bool> pick)=>selection.All(id=>pick(rules[id]))?CheckState.Checked:
                    selection.Any(id=>pick(rules[id]))?CheckState.Indeterminate:CheckState.Unchecked;
                latest.CheckState=Value(r=>r.Latest);follow.CheckState=Value(r=>r.Follow);
                note.Text=selection.Any(id=>rules[id].Latest)?"只追加最新集":Paused?"已暂停 · 恢复后下载":"取消勾选会暂停该集，保留进度。";
            }
            void ApplyRule(string[] selection){
                batch=true;list.BeginUpdate();
                foreach(ListViewItem row in list.Items){
                    var ep=(Episode)row.Tag!;
                    if(!selection.Contains(ep.Id))continue;
                    var rule=rules[ep.Id];
                    if(rule.Latest&&ep.Job==null)row.Checked=ep.Number==rule.Last;
                    if(rule.Latest&&ep.Job!=null)row.Checked=prefs.Resume.Contains(ep.Hash)||state.ExternalJobs.ContainsKey(ep.Hash)||
                        tasks.TryGetValue(ep.Hash,out var current)&&(current.progress>=1||!Stopped(current));
                    row.ForeColor=Locked(ep)?muted:ink;
                }
                list.EndUpdate();batch=false;Count();RefreshRules();
            }
            scope.SelectedIndexChanged+=(_,_)=>RefreshRules();
            scope.SelectedIndex=0;
            latest.Click+=(_,_)=>{var ids=Scope();foreach(var id in ids)rules[id].Latest=latest.Checked;ApplyRule(ids);};
            follow.Click+=(_,_)=>{foreach(var id in Scope())rules[id].Follow=follow.Checked;RefreshRules();};
            ApplyRule(Scope());
            Command(f,"全选",24,bottom,85,()=>Mark(true));Command(f,"清空",118,bottom,85,()=>Mark(false));
            if(!Paused)Command(f,"完整下载",482,bottom,116,()=>{
                // Explicit full download also turns off latest-only for the
                // selected scope, unlocks older episodes and follows future ones.
                foreach(var id in Scope()){rules[id].Latest=false;rules[id].Follow=true;}
                RefreshRules();Mark(true);f.DialogResult=DialogResult.OK;
            });
            Command(f,Paused?"保存计划":"下载所选",610,bottom,145,()=>f.DialogResult=DialogResult.OK,true);
        }
        Command(f,"取消",370,bottom,98,f.Close);
        ScaleDialog(f);
        list.HandleCreated+=(_,_)=>FitList(list,233,60,108);
        list.ClientSizeChanged+=(_,_)=>FitList(list,233,60,108);
        f.Shown+=(_,_)=>FitList(list,233,60,108);
        if(testing)f.Opacity=0;
        var result=f.ShowDialog(this);
        if(result!=DialogResult.OK)return;
        if(play){if(f.Tag is Episode x)_=Play(x.Hash);return;}
        var keys=list.CheckedItems.Cast<ListViewItem>().Select(i=>((Episode)i.Tag!).Key).ToHashSet();
        if(Paused){
            SavePlan(eps,keys,rules);
            status.Text="已保存，继续下载后同步。";return;
        }
        BeginInvoke((Action)(()=>{_=ApplySelection(eps,keys,rules);}));
    }
    void Playback(List<Episode> eps){
        var first=eps[0];using var f=Dialog("选集播放",745,479);
        Put(f,new PictureBox{Image=covers.GetValueOrDefault(first.Id),SizeMode=PictureBoxSizeMode.Zoom,BackColor=soft},22,24,177,249);
        Say(f,first.Name,22,280,181,80,true);
        int done=eps.Count(e=>tasks.GetValueOrDefault(e.Hash)?.progress>=1);
        Say(f,$"共 {eps.Count} 集  ·  {done} 集可播放",222,20,365,35,true);
        
        var latest=Put(f,new SwitchBox{Text="只追最新集",Checked=prefs.LatestOnly.Contains(first.Id),Enabled=!busy},22,369,195,32);
        Tip(latest,"开启后自动追更新集，保留已有下载。修改立即保存。");
        latest.CheckedChanged+=(_,_)=>SetLatest(first.Id,latest.Checked);
        var grid=Put(f,new ShelfPanel(),222,70,500,321);
        foreach(var ep in eps){
            bool ready=ep.Job?.Local==true||tasks.GetValueOrDefault(ep.Hash) is {progress:>=1};
            var btn=new SoftButton{Text=$"第 {ep.Number:00} 集",Tag=ep,Size=new(86,40),Margin=new Padding(4),Enabled=ready,BackColor=mint,ForeColor=accent};
            btn.Click+=(_,_)=>{f.Tag=ep;f.DialogResult=DialogResult.OK;};grid.Controls.Add(btn);
        }
        Command(f,"打开目录",22,410,174,()=>Open(eps.Select(x=>x.Job?.Folder).FirstOrDefault(Directory.Exists)??Host.Root));
        Command(f,"选集下载",472,410,124,()=>f.DialogResult=DialogResult.Retry,true);
        Command(f,"关闭",609,410,109,f.Close);
        ScaleDialog(f);
        f.Shown+=(_,_)=>{foreach(Control b in grid.Controls){b.Size=new(f.LogicalToDeviceUnits(86),f.LogicalToDeviceUnits(40));b.Margin=new Padding(f.LogicalToDeviceUnits(4));}};
        var r=f.ShowDialog(this);
        if(r==DialogResult.OK&&f.Tag is Episode e)_=Play(e.Hash);
        if(r==DialogResult.Retry)OpenSelection(false);
    }
}
