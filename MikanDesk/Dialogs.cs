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
    static Func<int> EngineButtons(Control f,int y,int width,int selected,Action<int>? change=null){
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
    void OpenSelection(bool play,bool whole=false,string? singleId=null){
        string[] ids=singleId!=null?[singleId]:library?(whole||!managing||picked.Count==0?shelf.Controls.OfType<Poster>().Select(p=>p.Id).ToArray():picked.ToArray())
            :Selected().Select(j=>IdOf(j.Key)).Distinct().ToArray();
        if(!library&&ids.Length==0)ids=Shows().Keys.ToArray();
        if(ids.Length==0){status.Text=!play&&Episodes().Any(e=>e.Job?.Local==true)?"本地已下载的番剧不在选集下载中，点击封面即可播放。":"当前没有可选番剧";return;}
        var eps=Episodes().Where(e=>ids.Contains(e.Id)&&!state.Blocked.Contains(e.Id)&&(play||e.Job?.Local!=true)).OrderBy(e=>e.Name).ThenBy(e=>e.Number).ToList();
        var waitingDirect=ids.Where(id=>DirectStore.All.ContainsKey(id)&&!Episodes().Any(e=>e.Id==id)).ToArray();
        if(waitingDirect.Length>0&&waitingDirect.Length==ids.Length){
            status.Text=play?"正在获取当前最新集…":"正在检索当前可下载的集数…";
            _=DownloadDirectAvailable(ids,!play&&whole,choose:!play&&!whole);
            return;
        }
        if(eps.Count==0){
            status.Text=ids.Length==1&&DirectStore.All.TryGetValue(ids[0],out var waiting)
                ?$"已追《{waiting.Title}》· 等待更新"
                :!play&&Episodes().Any(e=>ids.Contains(e.Id)&&e.Job?.Local==true)
                    ?"本地已下载的番剧不在选集下载中，点击封面即可播放。"
                    :"暂无可选剧集，请先追番并检查更新。";return;
        }
        if(working)return;
        if(!play&&busy){status.Text="正在同步，结束后可选择下载。播放不受影响。";return;}
        if(play&&ids.Length==1){Playback(eps);return;}
        bool wasWorking=working;working=!play;
        try{SelectEpisodes(play,whole,ids,eps);}finally{working=wasWorking;}
    }
    PlayOption EpisodeOption(Episode ep,bool playerReady){
        if(!state.Jobs.TryGetValue(ep.Key,out var job))
            return new("待下载","请先在「选集下载」中选择这集。");
        if(job.Hash!=ep.Hash||ep.Job==null)return new("已更新","任务已更新，请重新打开选集。");
        var t=tasks.GetValueOrDefault(ep.Hash);
        if(job.Local||t?.progress>=1||t==null&&MainReady(ep.Job))
            return new("可播放","点击播放已下载的视频。",true,true);
        return StreamOption(job,t,playerReady);
    }
    void SelectEpisodes(bool play,bool whole,string[] ids,List<Episode> eps){
        using var f=Dialog(play?"播放":"选集下载",780,play?508:548);
        Say(f,ids.Length==1?eps[0].Name:$"共 {ids.Length} 部番剧  ·  {eps.Count} 集",23,14,520,35,true);
        var tally=Say(f,"",551,14,210,35);
        var list=Put(f,new QueueList{OwnerDraw=false,View=View.Details,FullRowSelect=true,MultiSelect=play,HideSelection=false,CheckBoxes=!play,BorderStyle=BorderStyle.FixedSingle},24,63,732,338);
        list.Columns.Add("番剧",240);list.Columns.Add("集数",64);list.Columns.Add("进度",112);list.Columns.Add("发布版本",285);
        string Status(Episode e)=>e.Job?.Local==true?"已下载":state.ExternalJobs.ContainsKey(e.Hash)?"已交给扩展":tasks.TryGetValue(e.Hash,out var t)?t.progress>=1?"可播放":t.state=="stoppedDL"?"已暂停":t.state=="queuedDL"?"排队中":$"{t.progress:P1}":e.Job==null?"待选择":"待检查";
        foreach(var e in eps){
            bool on=e.Job==null?whole||prefs.Requested.Contains(e.Key):
                state.ExternalJobs.ContainsKey(e.Hash)||tasks.TryGetValue(e.Hash,out var t)&&(t.progress>=1||!Stopped(t))||prefs.Resume.Contains(e.Hash)||whole&&!Paused;
            list.Items.Add(new ListViewItem(new[]{e.Name,e.Number.ToString("00"),Status(e),e.Title}){Tag=e,Checked=on});
        }
        var rules=eps.GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>new EpisodeRule(g.Max(x=>x.Number),prefs.LatestOnly.Contains(g.Key),prefs.Follow(g.Key)));
        bool Locked(Episode e)=>e.Job!=null?(Paused||rules[e.Id].Latest):rules[e.Id].Latest&&e.Number<rules[e.Id].Last;
        bool batch=false;
        void Count(){if(!batch)tally.Text=play?"双击或按 Enter 播放":$"已勾选 {list.CheckedItems.Count} / {eps.Count} 集";}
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
        list.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.A){if(!play)Mark(true);e.SuppressKeyPress=true;}};
        Count();
        int bottom=play?450:490;
        // Scope changes only the rules being edited. Other titles keep their own values.
        using var refresh=new System.Windows.Forms.Timer{Interval=1000};
        if(play){
            list.MultiSelect=false;
            bool playerReady=StreamPlayerReady();
            var hint=Say(f,"选择一集查看播放条件。",24,409,732,32);
            Episode? SelectedEpisode()=>list.SelectedItems.Count==1?list.SelectedItems[0].Tag as Episode:null;
            void UpdateRows(){
                foreach(ListViewItem row in list.Items){
                    var ep=(Episode)row.Tag!;
                    var option=EpisodeOption(ep,playerReady);
                    string value=option.Label;
                    if(!option.Complete&&tasks.TryGetValue(ep.Hash,out var task))value+=$" {task.progress:P0}";
                    if(row.SubItems[2].Text!=value)row.SubItems[2].Text=value;
                }
                if(SelectedEpisode() is {} selected)hint.Text=EpisodeOption(selected,playerReady).Hint;
            }
            void Pick(){
                if(SelectedEpisode() is not {} x)return;
                var option=EpisodeOption(x,playerReady);
                if(!option.Allowed){hint.Text=option.Hint;return;}
                f.Tag=x;f.DialogResult=DialogResult.OK;
            }
            list.SelectedIndexChanged+=(_,_)=>hint.Text=SelectedEpisode() is {} ep?EpisodeOption(ep,playerReady).Hint:"请选择一集。";
            list.KeyDown+=(_,e)=>{if(e.KeyCode is Keys.Enter or Keys.Space){e.SuppressKeyPress=true;Pick();}};
            refresh.Tick+=(_,_)=>UpdateRows();
            UpdateRows();refresh.Start();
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
        list.HandleCreated+=(_,_)=>FitList(list,233,60,play?148:108);
        list.ClientSizeChanged+=(_,_)=>FitList(list,233,60,play?148:108);
        f.Shown+=(_,_)=>FitList(list,233,60,play?148:108);
        if(testing)f.Opacity=0;
        var result=f.ShowDialog(this);
        if(result!=DialogResult.OK)return;
        if(play){if(f.Tag is Episode x)_=Play(x.Hash,x.Job);return;}
        var keys=list.CheckedItems.Cast<ListViewItem>().Select(i=>((Episode)i.Tag!).Key).ToHashSet();
        if(Paused){
            SavePlan(eps,keys,rules);
            status.Text="已保存，继续下载后同步。";return;
        }
        BeginInvoke((Action)(()=>{_=ApplySelection(eps,keys,rules);}));
    }
    void Playback(List<Episode> eps){
        var first=eps[0];using var f=Dialog("选集播放",745,479);
        var items=eps.ToList();
        foreach(var ep in eps){
            if(ep.Job is not {ExtraFiles:{} files} owner||tasks.GetValueOrDefault(ep.Hash)?.progress<1)continue;
            foreach(string file in files){
                var clip=owner with{MainVideo=file,ExtraLabel="OP/ED "+ep.Number};
                if(MainReady(clip))items.Add(ep with{Job=clip,Title=Path.GetFileName(file)});
            }
        }
        eps=items.OrderBy(e=>ExtraOrder(e.Job?.ExtraLabel)).ThenBy(e=>e.Number).ThenBy(e=>e.Job?.ExtraLabel).ToList();
        Put(f,new CoverCard{Cover=covers.GetValueOrDefault(first.Id)},22,24,177,249);
        Say(f,first.Name,22,280,181,80,true);
        var summary=Say(f,"",222,20,500,35,true);
        bool playerReady=StreamPlayerReady();
        
        var latest=Put(f,new SwitchBox{Text="只追最新集",Checked=prefs.LatestOnly.Contains(first.Id),Enabled=!busy},22,369,195,32);
        latest.CheckedChanged+=(_,_)=>SetLatest(first.Id,latest.Checked);
        var grid=Put(f,new ShelfPanel(),222,62,500,234);
        var spec=Say(f,"",222,300,500,32,true);
        var detail=Say(f,"",222,332,500,30);
        var hint=Say(f,"",222,364,500,36);
        Episode current=first;
        string? failure=null;
        bool opening=false;
        spec.AutoEllipsis=detail.AutoEllipsis=true;
        void Describe(Episode ep){
            if(current!=ep)failure=null;
            current=ep;
            hint.Text=failure??EpisodeOption(ep,playerReady).Hint;
            var source=tasks.GetValueOrDefault(ep.Hash)?.name;
            var labels=PlaybackInfo(ep,source);
            spec.Text=labels.Main;detail.Text=labels.Detail;
        }
        Describe(eps.LastOrDefault(e=>e.Job?.Local==true||tasks.GetValueOrDefault(e.Hash)?.progress>=1)??first);
        foreach(var ep in eps){
            var btn=new SoftButton{Text=ep.Job?.ExtraLabel??$"第 {ep.Number:00} 集",Tag=ep,Size=new(86,48),Margin=new Padding(4),BackColor=mint,ForeColor=accent};
            btn.MouseEnter+=(_,_)=>Describe(ep);
            btn.Enter+=(_,_)=>Describe(ep);
            btn.Click+=async (_,_)=>{
                if(opening)return;
                failure=null;
                Describe(ep);
                if(!EpisodeOption(ep,playerReady).Allowed)return;
                opening=true;
                hint.Text="正在检查播放条件…";
                try{
                    if(await Play(ep.Hash,ep.Job)&&!f.IsDisposed){
                        if(f.Tag is SoftButton previous){previous.BackColor=mint;previous.ForeColor=accent;}
                        f.Tag=btn;btn.BackColor=aqua;btn.ForeColor=Color.White;
                    }
                    else if(!f.IsDisposed&&current==ep)failure=status.Text;
                }finally{opening=false;if(!f.IsDisposed)RefreshPlayback();}

            };
            grid.Controls.Add(btn);
        }
        void RefreshPlayback(){
            int done=0,streamable=0;
            foreach(SoftButton b in grid.Controls){
                var option=EpisodeOption((Episode)b.Tag!,playerReady);
                if(option.Complete)done++;
                else if(option.Allowed)streamable++;
                if(b.EpisodeStatus==option.Label)continue;
                b.EpisodeStatus=option.Label;
                b.AccessibleName=b.Text+" "+option.Label;
                b.AccessibleDescription=option.Hint;
                if(!option.Allowed||f.Tag!=b){
                    b.BackColor=option.Allowed?mint:soft;
                    b.ForeColor=option.Allowed?accent:muted;
                }
                b.Invalidate();
            }
            summary.Text=$"共 {eps.Count} 项  ·  可播放 {done}  ·  边下边看 {streamable}";
            var selected=EpisodeOption(current,playerReady);
            if(!selected.Allowed||selected.Complete)failure=null;
            if(!opening)hint.Text=failure??selected.Hint;
        }
        using var refresh=new System.Windows.Forms.Timer{Interval=1000};
        refresh.Tick+=(_,_)=>RefreshPlayback();
        RefreshPlayback();refresh.Start();
        Command(f,"打开目录",22,410,174,()=>Open(eps.Select(x=>x.Job?.Folder).FirstOrDefault(Directory.Exists)??Host.Root));
        SubtitleButton(f,222,410);
        Command(f,"选集下载",472,410,124,()=>f.DialogResult=DialogResult.Retry,true);
        Command(f,"关闭",609,410,109,f.Close);
        ScaleDialog(f);
        f.Shown+=(_,_)=>{foreach(Control b in grid.Controls){b.Size=new(f.LogicalToDeviceUnits(86),f.LogicalToDeviceUnits(48));b.Margin=new Padding(f.LogicalToDeviceUnits(4));}};
        if(testing)f.Opacity=0;
        var r=f.ShowDialog(this);
        if(r==DialogResult.Retry){
            if(DirectStore.All.ContainsKey(first.Id))_=DownloadDirectAvailable([first.Id],false,choose:true);
            else OpenSelection(false,singleId:library?first.Id:null);
        }
    }
}
