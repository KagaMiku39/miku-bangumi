using System.Diagnostics;
using System.Text;
using System.Text.Json;
partial class Desk{
    static Form Dialog(string title,int w,int h,Func<bool>? escape=null){
        var f=new Sheet{Text=title,FormBorderStyle=FormBorderStyle.None,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,BackColor=paper,ForeColor=ink,Font=new Font("Microsoft YaHei UI",10),KeyPreview=true};
        f.SuspendLayout();f.ClientSize=new(w,h);
        f.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;if(escape?.Invoke()!=true)f.Close();}};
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
    bool pickingPlayback;
    void OpenSelection(bool play,bool whole=false,string? singleId=null){
        if(pickingPlayback)return;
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
        if(play)pickingPlayback=true;else working=true;
        try{SelectEpisodes(play,whole,ids,eps);}
        finally{if(play)pickingPlayback=false;else working=false;}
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
        void Count(){if(!batch)tally.Text=play?"列表内双击或按 Enter 播放":$"已勾选 {list.CheckedItems.Count} / {eps.Count} 集";}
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
            BindPlaybackList(f,list,refresh);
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
    void Playback(List<Episode> eps,DirectSubscription? sub=null,Uri? testService=null){
        if(eps.Count==0&&sub==null){status.Text="暂无可选剧集";return;}
        var first=eps.FirstOrDefault()??new Episode("",sub!.Id,sub.Title,0,"","",null,null);var service=testing?testService:WatchService();
        using var f=Dialog("选集播放",service==null?745:975,479);
        var items=eps.ToList();
        foreach(var ep in eps){
            if(ep.Job is not {ExtraFiles:{} files} owner||tasks.GetValueOrDefault(ep.Hash)?.progress<1)continue;
            foreach(string file in files){
                var clip=owner with{MainVideo=file,ExtraLabel="OP/ED "+ep.Number};
                if(MainReady(clip))items.Add(ep with{Job=clip,Title=Path.GetFileName(file)});
            }
        }
        eps=items.OrderBy(e=>ExtraOrder(e.Job?.ExtraLabel)).ThenBy(e=>e.Number).ThenBy(e=>e.Job?.ExtraLabel).ToList();
        Put(f,new CoverCard{Cover=covers.GetValueOrDefault(first.Id)},22,24,177,sub==null?249:199);
        Say(f,first.Name,22,280,181,80,true);
        var summary=Say(f,"",222,sub==null?20:69,500,35,true);
        bool playerReady=StreamPlayerReady();
        
        var latest=Put(f,new SwitchBox{Text="只追最新集",Checked=prefs.LatestOnly.Contains(first.Id),Enabled=!busy},22,369,195,32);
        latest.CheckedChanged+=(_,_)=>SetLatest(first.Id,latest.Checked);
        var grid=Put(f,new ShelfPanel(),222,sub==null?62:108,500,sub==null?234:188);
        var spec=Say(f,"",222,300,500,32,true);
        var detail=Say(f,"",222,332,500,30);
        var hint=Say(f,"",222,364,500,36);
        Episode current=first;
        var failures=new Dictionary<Episode,string>();
        var owners=new Dictionary<string,Episode>(StringComparer.OrdinalIgnoreCase);
        string Hint(Episode ep,PlayOption option){
            if(!failures.TryGetValue(ep,out var reason))return service!=null&&option.Complete?"":option.Hint;
            return option.Allowed?reason:reason+" · "+option.Hint;
        }
        void StreamEnded(string hash,string reason){
            if(!f.IsDisposed&&owners.Remove(hash,out var ep))failures[ep]=reason;
        }
        bool opening=false;
        spec.AutoEllipsis=detail.AutoEllipsis=true;
        var catalogue=sub==null?null:new Catalogue(sub);
        void Describe(Episode ep){
            if(opening)return;
            current=ep;
            foreach(SoftButton b in grid.Controls){
                bool show=ReferenceEquals(b.Tag,ep);
                if(b.ShowingDetails==show)continue;
                b.ShowingDetails=show;b.Invalidate();
            }
            if(ep.Key==""){spec.Text="暂无已确认剧集";detail.Text="可立即同步或稍后重试";hint.Text="";return;}
            hint.Text=Hint(ep,Option(ep));
            var source=tasks.GetValueOrDefault(ep.Hash)?.name;
            var labels=PlaybackInfo(ep,source);
            if(ep.Number==0&&catalogue?.Missing.GetValueOrDefault(ep.Key) is {} special)labels.Main=special.Label;
            spec.Text=labels.Main;detail.Text=(service!=null&&labels.Detail=="发布信息未标注"?"":labels.Detail)+(sub==null||string.IsNullOrWhiteSpace(ep.Title)?"":" · "+ep.Title);
        }
        using var lifetime=new CancellationTokenSource();
        var token=lifetime.Token;
        f.FormClosed+=(_,_)=>lifetime.Cancel();
        var sync=sub==null?null:Command(f,"立即同步",608,16,112,()=>{});
        var schedule=sub==null?null:Say(f,catalogue!.Schedule(),222,9,382,26);
        var notice=sub==null?null:Say(f,"",222,35,382,25);
        Label? sourceSummary=null;
        if(sub!=null){
            sourceSummary=Say(f,sub.LastError==""?"来源 · 直连订阅":"后台上次错误 · "+sub.LastError,22,226,185,52);
            sync!.Name="detailSync";
        }
        var pickEpisodes=Command(f,"选集下载",472,410,124,()=>f.DialogResult=DialogResult.Retry,sub==null);
        var loading=sub==null?null:Put(f,new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=30},222,62,496,4);
        bool searching=false;
        DateTime started=default;
        if(sync!=null)sync.Click+=(_,_)=>_=Lookup(resync:true);
        string Activity()=>(DateTime.UtcNow-started).TotalSeconds<5?"正在查找片源…":"仍在查询 · 关闭可取消";
        void Progress(){
            if(sync==null)return;
            sync.Enabled=!opening&&!searching&&!PausedQueue;
            sync.Text=searching?"同步中…":PausedQueue?"暂停中":"同步本番";
            sync.BackColor=PausedQueue?paper:soft;
            sync.AccessibleDescription="立即同步当前番剧，已追番时按追更设置补集";
            schedule!.Text=PausedQueue?"同步已暂停 · 请返回主窗口点「继续全部」":catalogue!.Schedule();
            if(searching&&current.Key=="")detail.Text="正在获取剧集资料…";
            loading!.Visible=opening||searching;
            if(searching)notice!.Text=Activity();
        }
        PlayOption Option(Episode ep){
            if(catalogue==null)return EpisodeOption(ep,playerReady);
            if(ep.Job!=null){
                var result=EpisodeOption(ep,playerReady);
                if(ep.Job.Local&&result.Complete)return result with{Label="本地可播"};
                if(!result.Complete&&tasks.TryGetValue(ep.Hash,out var task)&&!result.Hint.Contains("已下载")){
                    if(result.Label=="需换播放器")
                        return new("下载中",$"已加入下载 · 进度 {task.progress:P1} · 边看请在设置 → 常规选 PotPlayer 或 VLC");
                    return result with{Hint=$"进度 {task.progress:P1} · "+result.Hint};
                }
                return result;
            }
            if(catalogue.Missing.TryGetValue(ep.Key,out var date))
                return new(date.Status,(date.Date?.ToString("yyyy-MM-dd")??"日期待确认")+(string.IsNullOrWhiteSpace(date.Title)?"":" · "+date.Title)+" · 点集数重新查源");
            if(PausedQueue)return new("已暂停","请先继续全部，再点集下载。");
            return new("可下载",playerReady?$"点击下载并边看 · {prefs.Player}":"点击仅下载 · 边看请在设置 → 常规选 PotPlayer 或 VLC",true);
        }
        async Task Lookup(Episode? requested=null,bool resync=false){
            if(searching||opening||sub==null||token.IsCancellationRequested)return;
            if(resync&&PausedQueue){Progress();return;}
            searching=true;started=DateTime.UtcNow;Progress();
            try{
                int revision=pauseRevision;
                bool followed=DirectStore.All.GetValueOrDefault(sub.Id)==sub;
                if(resync)RefreshReleaseSources(sub);
                var error=await LoadCatalogue(sub,catalogue!,token);
                while(opening)await Task.Delay(100,token);
                token.ThrowIfCancellationRequested();
                string? result=null;
                if(resync&&followed){
                    if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)result="追番已取消";
                    else if(PausedQueue||revision!=pauseRevision||state.Blocked.Contains(sub.Id))result="已暂停 · 继续后请立即同步";
                    else if(catalogue!.DatesError!="")result="播出资料查询失败 · 请重试";
                    else if(directWorking||busy||working||directPlanning||switchRunning)result="任务处理中 · 请稍后重试";
                    else{
                        var recovery=sub.RestoreEpisodes.Keys.Select(n=>sub.Id+"-"+n).Where(k=>!state.Jobs.ContainsKey(k)).ToArray();
                        int count=state.Jobs.Values.Count(j=>IdOf(j.Key)==sub.Id);
                        var sources=catalogue!.AiredSources();
                        await DownloadDirectAvailable([sub.Id],false,skipRemoved:true,prepared:new(sources,catalogue.SourceError));
                        token.ThrowIfCancellationRequested();
                        int added=state.Jobs.Values.Count(j=>IdOf(j.Key)==sub.Id)-count;
                        result=added>0?(recovery.Count(state.Jobs.ContainsKey)==added?$"已重新加入 {added} 集":$"已添加 {added} 集")+(sub.LastError==""?"":" · 部分失败，请重试"):
                            sub.LastError!=""?"同步失败 · 请重试":sources.Count==0?"等待新集 · 暂无可用的已播集":status.Text;
                    }
                }
                while(opening)await Task.Delay(100,token);
                token.ThrowIfCancellationRequested();
                var known=Episodes().Where(e=>e.Id==sub.Id).ToList();
                known.AddRange(items.Where(e=>e.Job?.ExtraLabel!=null&&!known.Contains(e)));
                failures.Clear();
                eps=catalogue!.Merge(known,BestDirectRelease);
                grid.SuspendLayout();
                try{
                    var playing=(f.Tag as SoftButton)?.Tag as Episode;
                    f.Tag=null;
                    foreach(var old in grid.Controls.Cast<Control>().ToArray())old.Dispose();
                    foreach(var ep in eps)AddButton(ep);
                    if(playing!=null)f.Tag=grid.Controls.OfType<SoftButton>().FirstOrDefault(b=>
                        b.Tag is Episode item&&item.Key==playing.Key&&item.Hash==playing.Hash&&item.Job?.MainVideo==playing.Job?.MainVideo);
                }finally{grid.ResumeLayout();}
                schedule!.Text=catalogue.Schedule();
                var picked=requested==null?null:eps.FirstOrDefault(e=>requested.Number>0?
                    e.Number==requested.Number&&e.Job?.ExtraLabel==null:e.Key==requested.Key);
                Describe(picked??eps.FirstOrDefault(e=>e.Key==current.Key)??eps.FirstOrDefault()??first);
                string outcome=error!=""?"查询异常 · "+error:eps.Count==0?"等待新集 · 暂无资料或片源":
                    requested!=null&&(picked==null||catalogue.Missing.ContainsKey(picked.Key))?"暂无可用片源":"已查到 "+eps.Count+" 项";
                var names=catalogue.Rows.Select(r=>r.Source).Distinct().Take(3);
                string origin=catalogue.SourceError!=""?"片源 · "+catalogue.SourceError:catalogue.Rows.Count==0?"直连片源 / Bangumi":string.Join("、",names);
                sourceSummary!.Text="来源 · "+origin+Environment.NewLine+(PausedQueue?"已暂停":sub.LastError!=""?"上次失败 · 可立即同步":
                    prefs.LatestOnly.Contains(sub.Id)?"只追最新集":sub.RestoreEpisodes.Count>0?$"待回补 {sub.RestoreEpisodes.Count} 集":sub.ExternalDetached.Count>0?"已跳过外部任务":sub.Dismissed.Any(n=>n>sub.Baseline)?"旧移除项请手动选集":"");
                notice!.Text=$"{DateTime.Now:HH:mm:ss}  "+(result??outcome);
                if(picked!=null&&!catalogue.Missing.ContainsKey(picked.Key)){
                    searching=false;
                    grid.Controls.OfType<SoftButton>().First(b=>ReferenceEquals(b.Tag,picked)).PerformClick();
                }
            }catch(OperationCanceledException)when(token.IsCancellationRequested){}
            catch(Exception ex){if(!token.IsCancellationRequested)notice!.Text="同步失败 · "+Sync.Explain(ex);}
            finally{searching=false;if(!token.IsCancellationRequested){Progress();RefreshPlayback();}}
        }
        void AddButton(Episode row){
            var ep=row;
            string? label=catalogue?.Missing.GetValueOrDefault(ep.Key)?.Label;
            var btn=new SoftButton{Text=ep.Job?.ExtraLabel??(string.IsNullOrEmpty(label)?$"第 {ep.Number:00} 集":label),
                Tag=ep,Size=new(86,48),Margin=new Padding(4),BackColor=mint,ForeColor=accent};
            if(f.Visible){btn.Size=f.LogicalToDeviceUnits(btn.Size);btn.Margin=new Padding(f.LogicalToDeviceUnits(4));}
            btn.MouseEnter+=(_,_)=>Describe(ep);
            btn.Enter+=(_,_)=>Describe(ep);
            btn.Click+=async (_,_)=>{
                if(opening){hint.Text="正在处理，请勿重复点击";return;}
                Describe(ep);
                if(ep.Job==null&&catalogue!=null){
                    if(!Option(ep).Allowed&&!catalogue.Missing.ContainsKey(ep.Key))return;
                    if(searching){hint.Text="正在查找片源，请稍候";return;}
                    if(catalogue.Missing.ContainsKey(ep.Key)){await Lookup(ep);return;}
                }else if(!Option(ep).Allowed&&!(sub!=null&&Option(ep).Label is "等元数据" or "待载入"))return;
                failures.Remove(ep);
                opening=true;Progress();
                hint.Text="正在检查播放条件…";
                try{
                    bool added=ep.Job==null;
                    if(added){
                        if(sub==null||catalogue==null)return;
                        hint.Text="正在加入下载…";
                        var job=await QueueEpisode(sub,ep,catalogue,token);
                        token.ThrowIfCancellationRequested();
                        ep=ep with{Job=job,Hash=job.Hash,Title=job.Title};
                        current=ep;btn.Tag=ep;
                        int index=eps.IndexOf(row);
                        if(index>=0)eps[index]=ep;
                    }
                    if(added||Option(ep).Label is "等元数据" or "待载入"){
                        hint.Text="等待数据 · 正在载入任务与文件信息…";
                        await AwaitEpisode(ep,token);
                    }
                    token.ThrowIfCancellationRequested();
                    var option=Option(ep);
                    if(!option.Allowed)return;
                    owners[ep.Hash]=ep;
                    if(!option.Complete)hint.Text="正在缓冲 · 等待已校验分片…";
                    if(await Play(ep.Hash,ep.Job)&&!token.IsCancellationRequested)f.Tag=btn;
                    else if(!token.IsCancellationRequested)failures[ep]=status.Text;
                }catch(OperationCanceledException)when(token.IsCancellationRequested){}
                catch(Exception ex){failures[ep]="添加失败 · "+(ex is InvalidOperationException?ex.Message:Sync.Explain(ex))+" · 点击重试";}
                finally{opening=false;if(!token.IsCancellationRequested){Progress();Describe(ep);RefreshPlayback();}}
            };
            grid.Controls.Add(btn);
        }
        foreach(var ep in eps)AddButton(ep);
        Describe(eps.LastOrDefault(e=>e.Job?.Local==true||tasks.GetValueOrDefault(e.Hash)?.progress>=1)??first);
        void RefreshPlayback(){
            int done=0,streamable=0,available=0;
            foreach(SoftButton b in grid.Controls){
                var ep=(Episode)b.Tag!;
                var option=Option(ep);
                if(ep.Job!=null&&!option.Complete&&streams?.Has(ep.Hash)==true)owners.TryAdd(ep.Hash,ep);
                if(option.Label=="可下载")available++;
                if(option.Complete)done++;
                else if(ep.Job!=null&&option.Allowed)streamable++;
                if(option.Complete&&b.EpisodeStatus!=option.Label)failures.Remove(ep);
                b.AccessibleDescription=Hint(ep,option);
                bool selected=option.Allowed&&f.Tag==b;
                b.BackColor=selected?aqua:option.Allowed?mint:soft;
                b.ForeColor=selected?Color.White:option.Allowed?accent:muted;
                if(b.EpisodeStatus==option.Label)continue;
                b.EpisodeStatus=option.Label;
                b.AccessibleName=b.Text+" "+option.Label;
                b.Invalidate();
            }
            summary.Text=$"共 {eps.Count} 项  ·  可播放 {done}  ·  边下边看 {streamable}"+(sub==null?"":$"  ·  可下载 {available}");
            if(sub!=null){
                Progress();
                if(DirectStore.All.GetValueOrDefault(sub.Id)==sub)
                    pickEpisodes.Enabled=!searching&&!opening&&!PausedQueue&&(available>0||sub.Dismissed.Any(n=>n>sub.Baseline));
            }
            if(!opening&&current.Key!="")hint.Text=Hint(current,Option(current));
        }
        using var refresh=new System.Windows.Forms.Timer{Interval=1000};
        refresh.Tick+=(_,_)=>RefreshPlayback();
        RefreshPlayback();refresh.Start();
        Command(f,"打开目录",22,410,174,()=>Open(eps.Select(x=>x.Job?.Folder).FirstOrDefault(Directory.Exists)??Host.Root));
        SubtitleButton(f,222,410);
        Command(f,"关闭",609,410,109,f.Close);
        if(service!=null)WatchPanel(f,service,first.Id,()=>current,()=>eps,()=>opening||searching,token);
        ScaleDialog(f);
        f.Shown+=(_,_)=>{foreach(Control b in grid.Controls){b.Size=new(f.LogicalToDeviceUnits(86),f.LogicalToDeviceUnits(48));b.Margin=new Padding(f.LogicalToDeviceUnits(4));}};
        if(sub!=null)f.Shown+=(_,_)=>_=Lookup();
        if(testing)f.Opacity=0;
        DialogResult r;
        Streams.Ended+=StreamEnded;
        try{r=f.ShowDialog(this);}finally{lifetime.Cancel();refresh.Stop();Streams.Ended-=StreamEnded;}
        if(r==DialogResult.Retry){
            if(sub!=null)pickingPlayback=false;
            if(DirectStore.All.ContainsKey(first.Id))_=DownloadDirectAvailable([first.Id],false,choose:true);
            else OpenSelection(false,singleId:library?first.Id:null);
        }
    }
}
