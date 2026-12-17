using System.Diagnostics;
partial class Desk{
    static Form Dialog(string title,int w,int h){
        var f=new Form{Text=title,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,BackColor=paper,ForeColor=ink,Font=new Font("Microsoft YaHei UI",10),KeyPreview=true};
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
    void Settings(){
        using var f=Dialog("设置",650,425);
        Say(f,Linked?"蜜柑订阅  ·  已绑定":"蜜柑订阅",24,16,360,32,true);
        Command(f,"打开蜜柑",500,16,124,()=>Open(site));
        var source=Put(f,new TextBox{UseSystemPasswordChar=true,PlaceholderText=Linked?"粘贴新链接以更换订阅":"粘贴个人 RSS 链接",BorderStyle=BorderStyle.None,Font=new Font("Microsoft YaHei UI",10)},36,73,574,25);
        var frame=Put(f,new Panel{BackColor=soft},24,64,600,40);
        frame.SizeChanged+=(_,_)=>{using var p=Glass.Round(frame.ClientRectangle,frame.LogicalToDeviceUnits(10));var old=frame.Region;frame.Region=new Region(p);old?.Dispose();};
        frame.Click+=(_,_)=>source.Focus();frame.SendToBack();
        var mirror=Put(f,new CheckBox{Text="优先使用备用站 mikanime.tv（共享订阅令牌）",Checked=prefs.Mirror},24,117,600,27);
        var manual=Put(f,new CheckBox{Text="新番先选集",Checked=prefs.ManualNew},24,150,600,27);
        Say(f,"新任务默认使用",24,193,290,32,true);
        var engine=EngineButtons(f,232,600,prefs.Engine=="Thunder"?1:prefs.Engine=="BitComet"?2:0);
        void Browse(ExternalKind k){
            using var dlg=new OpenFileDialog{Title="选择"+External.Name(k),Filter="程序 (*.exe)|*.exe"};
            if(dlg.ShowDialog(f)!=DialogResult.OK)return;
            try{External.SetPath(k,dlg.FileName);}catch{MessageBox.Show(f,"请选择对应的客户端。");}
        }
        var more=new ContextMenuStrip();
        more.Items.Add("选择迅雷路径",null,(_,_)=>Browse(ExternalKind.Thunder));
        more.Items.Add("选择比特彗星路径",null,(_,_)=>Browse(ExternalKind.BitComet));
        more.Items.Add("内置下载管理",null,(_,_)=>Downloader.Launch(Downloader.Exe));
        more.Items.Add("恢复追踪",null,(_,_)=>RestoreTracking());
        var extra=Command(f,"更多选项",24,286,127,()=>more.Show(Cursor.Position));
        f.Disposed+=(_,_)=>more.Dispose();
        bool bind=false;
        var apply=Command(f,"保存",450,365,174,()=>{
            string url=source.Text.Trim();
            if(url!=""&&!Feed.Personal(url)){MessageBox.Show(f,"请粘贴蜜柑个人 RSS 链接，需含 MyBangumi 和 token。");return;}
            if(engine()>0&&!External.Installed((ExternalKind)(engine()-1))){MessageBox.Show(f,"未检测到所选扩展，请先安装或定位客户端。");return;}
            if(engine()==1&&prefs.Engine!="Thunder"&&MessageBox.Show(f,"迅雷可能需要逐集确认，设为默认？","迅雷扩展",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            prefs.Engine=engine() switch{1=>"Thunder",2=>"BitComet",_=>"Default"};
            prefs.ManualNew=manual.Checked;prefs.Mirror=mirror.Checked;Feed.PreferMirror=prefs.Mirror;prefs.Save();
            if(url!=""){rss.Text=url;bind=true;}
            f.DialogResult=DialogResult.OK;
        },true);
        source.TextChanged+=(_,_)=>apply.Text=source.Text.Trim()==""?"保存":"绑定订阅";
        Command(f,"取消",322,365,112,f.Close);
        source.Enabled=apply.Enabled=!busy&&!working;
        if(busy||working)Say(f,"正在处理任务，结束后可保存。",24,365,290,36);
        ScaleDialog(f);
        bool old=working;working=true;
        try{if(f.ShowDialog(this)!=DialogResult.OK)return;}finally{working=old;}
        if(bind)_=Run(true);else status.Text="已保存";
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
        var eps=Episodes().Where(e=>ids.Contains(e.Id)&&!state.Blocked.Contains(e.Id)).OrderBy(e=>e.Name).ThenBy(e=>e.Number).ToList();
        if(eps.Count==0){status.Text="暂无可选剧集，请先绑定订阅并检查更新。";return;}
        if(working)return;
        if(!play&&busy){status.Text="正在同步，结束后可选择下载。播放不受影响。";return;}
        if(!play&&Paused){status.Text="全部下载已暂停，请先点「继续下载」再选择下载。";return;}
        if(play&&ids.Length==1){Playback(eps);return;}
        bool wasWorking=working;working=true;
        try{SelectEpisodes(play,whole,ids,eps);}finally{working=wasWorking;}
    }
    void SelectEpisodes(bool play,bool whole,string[] ids,List<Episode> eps){
        using var f=Dialog(play?"播放":"选集下载",780,508);
        Say(f,ids.Length==1?eps[0].Name:$"共 {ids.Length} 部番剧  ·  {eps.Count} 集",23,14,520,35,true);
        var tally=Say(f,"",551,14,210,35);
        var list=Put(f,new ListView{View=View.Details,FullRowSelect=true,MultiSelect=true,HideSelection=false,CheckBoxes=!play,ShowItemToolTips=true,BorderStyle=BorderStyle.FixedSingle},24,63,732,338);
        list.Columns.Add("番剧",240);list.Columns.Add("集数",64);list.Columns.Add("进度",112);list.Columns.Add("发布版本",285);
        string Status(Episode e)=>state.ExternalJobs.ContainsKey(e.Hash)?"已交给扩展":tasks.TryGetValue(e.Hash,out var t)?t.progress>=1?"可播放":t.state=="stoppedDL"?"已暂停":t.state=="queuedDL"?"排队中":$"{t.progress:P1}":e.Job==null?"待选择":"待检查";
        foreach(var e in eps){
            bool on=whole||tasks.TryGetValue(e.Hash,out var t)&&t.state!="stoppedDL"||state.ExternalJobs.ContainsKey(e.Hash);
            list.Items.Add(new ListViewItem(new[]{e.Name,e.Number.ToString("00"),Status(e),e.Title}){Tag=e,Checked=on,ToolTipText=e.Title});
        }
        void Count()=>tally.Text=play?"双击已完成的剧集播放":$"勾选 {list.CheckedItems.Count} / {eps.Count} 集";
        void Mark(bool value){list.BeginUpdate();foreach(ListViewItem row in list.Items)row.Checked=value;list.EndUpdate();Count();}
        list.ItemChecked+=(_,_)=>Count();
        list.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.A){if(play){foreach(ListViewItem row in list.Items)row.Selected=true;}else Mark(true);e.SuppressKeyPress=true;}};
        Count();
        bool mixed=ids.Select(prefs.Follow).Distinct().Count()>1;
        var follow=Put(f,new CheckBox{Text="自动追加后续新集",Visible=!play,ThreeState=mixed,
            CheckState=mixed?CheckState.Indeterminate:prefs.Follow(ids[0])?CheckState.Checked:CheckState.Unchecked},24,408,225,35);
        if(!play&&mixed)Tip(follow,"横线表示保留各部番剧原有设置");
        if(play){
            void Pick(){if(list.SelectedItems.Count>0&&list.SelectedItems[0].Tag is Episode x){if(tasks.GetValueOrDefault(x.Hash)?.progress>=1){f.Tag=x;f.DialogResult=DialogResult.OK;}else MessageBox.Show(f,"这集还未下载完成。");}}
            list.DoubleClick+=(_,_)=>Pick();Command(f,"播放所选",598,450,157,Pick,true);
        }else{
            Command(f,"全选",24,450,85,()=>Mark(true));Command(f,"清空",118,450,85,()=>Mark(false));
            Command(f,"全部下载",482,450,116,()=>{Mark(true);f.DialogResult=DialogResult.OK;});
            Command(f,"下载所选",610,450,145,()=>f.DialogResult=DialogResult.OK,true);
            Say(f,"取消勾选会暂停该集，保留进度",452,408,300,35);
        }
        Command(f,"取消",370,450,98,f.Close);
        ScaleDialog(f);
        f.Shown+=(_,_)=>{int[] widths=[233,60,108,290];for(int n=0;n<4;n++)list.Columns[n].Width=f.LogicalToDeviceUnits(widths[n]);};
        var result=f.ShowDialog(this);
        if(result!=DialogResult.OK)return;
        if(play){if(f.Tag is Episode x)_=Play(x.Hash);return;}
        var keys=list.CheckedItems.Cast<ListViewItem>().Select(i=>((Episode)i.Tag!).Key).ToHashSet();
        bool? auto=follow.CheckState==CheckState.Indeterminate?null:follow.Checked;
        BeginInvoke((Action)(()=>{_=ApplySelection(eps,keys,auto);}));
    }
    void Playback(List<Episode> eps){
        var first=eps[0];using var f=Dialog("选集播放",745,479);
        Put(f,new PictureBox{Image=covers.GetValueOrDefault(first.Id),SizeMode=PictureBoxSizeMode.Zoom,BackColor=soft},22,24,177,249);
        Say(f,first.Name,22,280,181,80,true);
        int done=eps.Count(e=>tasks.GetValueOrDefault(e.Hash)?.progress>=1);
        Say(f,$"共 {eps.Count} 集  ·  {done} 集可播放",222,20,365,35,true);
        
        var grid=Put(f,new ShelfPanel(),222,70,500,321);
        foreach(var ep in eps){
            bool ready=tasks.GetValueOrDefault(ep.Hash)?.progress>=1;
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
