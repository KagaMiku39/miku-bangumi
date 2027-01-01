using System.Drawing.Imaging;
using System.Reflection;

partial class Desk {
    // REQ-046: the library's normal single-click stays tied to episodes, while
    // batch management turns the same cards into a multi-select surface whose
    // unsubscribe action only removes the chosen direct subscriptions.
    internal void ExerciseLibraryBatchManage(){
        CheckDetachedPoster();
        string root=Host.Root;
        string dirA=Path.Combine(root,"管理甲"),dirB=Path.Combine(root,"管理乙"),dirLocal=Path.Combine(root,"本地视频甲");
        string hashA=new('a',40),hashB=new('b',40),hashM=new('e',40),hashL=new('f',40);
        var savedJobs=state.Jobs.ToDictionary(p=>p.Key,p=>p.Value);
        var savedBlocked=state.Blocked.ToArray();
        var savedIntents=state.DirectAddIntents.ToDictionary(p=>p.Key,p=>p.Value);
        var savedOrder=DirectPlanStore.Data.ShowOrder.ToList();
        var savedDirect=DirectStore.All.ToDictionary(p=>p.Key,p=>p.Value);
        var savedTasks=tasks.ToDictionary(p=>p.Key,p=>p.Value);
        var savedLatest=prefs.LatestOnly.ToArray();
        var savedManual=prefs.ManualThrough.ToDictionary(p=>p.Key,p=>p.Value);
        var savedRequested=prefs.Requested.ToArray();
        var savedResume=prefs.Resume.ToArray();
        bool savedMikan=prefs.MikanEnabled;
        int savedSeason=shelfSeason,savedDay=shelfDay;
        try{
            state.Jobs.Clear();state.Blocked.Clear();state.DirectAddIntents.Clear();DirectStore.All.Clear();tasks.Clear();
            picked.Clear();anchor=null;search.Clear();
            prefs.MikanEnabled=false;
            prefs.LatestOnly.Clear();prefs.ManualThrough.Clear();prefs.Requested.Clear();prefs.Resume.Clear();
            Directory.CreateDirectory(dirA);Directory.CreateDirectory(dirB);Directory.CreateDirectory(dirLocal);
            File.WriteAllBytes(Path.Combine(dirA,"01.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(dirB,"01.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(dirLocal,"01.mkv"),[1,2,3]);
            foreach(var (id,name,day) in new[]{("9501","管理甲",1),("9502","管理乙",2),("9503","管理丙",3)})
                DirectStore.All[id]=new(){Id=id,Title=name,Baseline=1,Day=day};
            state.Jobs["9501-1"]=new("9501-1","管理甲",1,"第 1 集",hashA,dirA);
            state.Jobs["9502-1"]=new("9502-1","管理乙",1,"第 1 集",hashB,dirB);
            state.Jobs["4598-1"]=new("4598-1","本地视频甲",1,"本地剧集",hashL,dirLocal,Local:true,FileName:"01.mkv");
            state.Jobs["9504-1"]=new("9504-1","蜜柑番剧",1,"第 1 集",hashM,Path.Combine(root,"蜜柑番剧"));
            tasks[hashA]=new Transfer(hashA,"管理甲","downloading",0.25,0,"",dirA,100);
            tasks[hashB]=new Transfer(hashB,"管理乙","downloading",0.50,0,"",dirB,100);
            var relA=new DirectRelease("NYAA","管理甲 第 2 集",new string('c',40),"","",2,300,100,5);
            var relB=new DirectRelease("NYAA","管理乙 第 2 集",new string('d',40),"","",2,300,100,5);
            var relC=new DirectRelease("NYAA","管理丙 第 2 集",new string('9',40),"","",2,300,100,5);
            state.DirectAddIntents["9501-2"]=new("9501-2","9501","管理甲",relA,Path.Combine(root,Feed.FolderName("管理甲")),JobOrigin.AutoFollow,false,false,false,false,false);
            state.DirectAddIntents["9502-2"]=new("9502-2","9502","管理乙",relB,Path.Combine(root,Feed.FolderName("管理乙")),JobOrigin.AutoFollow,false,false,false,false,false);
            state.DirectAddIntents["9503-2"]=new("9503-2","9503","管理丙",relC,Path.Combine(root,Feed.FolderName("管理丙")),JobOrigin.AutoFollow,false,false,false,false,false);
            prefs.LatestOnly.UnionWith(["9501","9502","9503"]);
            prefs.ManualThrough["9501"]=5;prefs.ManualThrough["9502"]=7;prefs.ManualThrough["9503"]=9;
            prefs.Requested.UnionWith(["9501-2","9502-2","9503-2"]);
            state.Save();DirectStore.Save();prefs.Save();
            ShowInTaskbar=false;Opacity=0;Show();Switch(true);SelectSeason(0);SelectDay(-1);UpdateShelf();Application.DoEvents();
            Poster Card(string id)=>shelf.Controls.OfType<Poster>().Single(p=>p.Id==id);
            void Click(Poster p)=>typeof(Control).GetMethod("OnMouseClick",BindingFlags.NonPublic|BindingFlags.Instance)!
                .Invoke(p,[new MouseEventArgs(MouseButtons.Left,1,20,20,0)]);
            void Shot(string name,Control? surface=null){
                surface??=this;
                using var bitmap=new Bitmap(surface.Width,surface.Height);
                surface.DrawToBitmap(bitmap,new Rectangle(Point.Empty,surface.Size));
                bitmap.Save(name+".png",ImageFormat.Png);
            }
            DesktopTests.Check(shelf.Controls.OfType<Poster>().Count()==5,"batch management fixture shows direct, local and Mikan cards");
            DesktopTests.Check(managing==false&&manageButton.Text=="批量管理"&&shelfActions[1]==manageButton&&
                manageActions.All(b=>!b.Visible)&&!shelfActions.Any(b=>b.Text=="取消追番"),
                "normal library toolbar opens batch management instead of a single unsubscribe action");
            Shot("req046-normal");

            void Pair(string stateName){
                var original=ClientSize;
                ClientSize=new Size(LogicalToDeviceUnits(MinWidth),LogicalToDeviceUnits(MinHeight));
                Console.WriteLine($"REQ-049 {stateName} DPI={DeviceDpi} client={ClientSize}");
                foreach(bool dark in new[]{false,true}){
                    SetTheme(dark);Application.DoEvents();
                    Shot("req049-"+stateName+(dark?"-dark":"-light"));
                }
                SetTheme(false);ClientSize=original;Application.DoEvents();
            }
            ToolStripMenuItem ActionFor(string id,string name)=>Card(id).ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text==name);
            bool Clean()=>!managing&&picked.Count==0&&anchor==null&&hints.Text==""&&ShelfPosters().All(p=>!p.Picked);
            void CheckPlan(Action open,string label,params string[] titles){
                var prior=picked.ToHashSet();var priorAnchor=anchor;
                bool SameSelection()=>picked.SetEquals(prior)&&anchor==priorAnchor&&(managing||Clean());
                bool correct=false;
                BeginInvoke((Action)(()=>{
                    var d=OwnedForms.Single(f=>f.Visible&&f.Text=="下载计划");
                    var scope=d.Controls.OfType<ChoiceBar>().Single(c=>c.AccessibleName=="下载范围");
                    var rows=d.Controls.OfType<ListBox>().Single().Items.Cast<object>().Select(x=>x.ToString()!).ToArray();
                    if(!managing&&label=="仅此番")Shot("req049-plan",d);
                    correct=SameSelection()&&scope.Controls[0].Text==label&&(label!="仅此番"||scope.Controls.Count==1)&&
                        rows.Length==titles.Length&&titles.All(title=>rows.Any(r=>r.Contains(title)));
                    d.Close();
                }));
                open();Application.DoEvents();
                DesktopTests.Check(correct&&SameSelection(),$"{label} targets {string.Join(",",titles)} without changing shelf selection or anchor");
            }
            int selectionDialogs=0;
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Visible&&f.Text=="选集播放");
                Shot("req049-play",dialog);
                selectionDialogs++;dialog.Close();
            }));
            Click(Card("9501"));Application.DoEvents();
            DesktopTests.Check(selectionDialogs==1&&Clean(),"normal click opens only the target episode selector without retaining selection");

            var second=Card("9502");
            foreach(var keyCode in new[]{Keys.Enter,Keys.Space}){
                bool target=false;
                second.Focus();
                var args=new KeyEventArgs(keyCode);
                BeginInvoke((Action)(()=>{
                    var d=OwnedForms.Single(f=>f.Visible&&f.Text=="选集播放");
                    target=Clean()&&d.Controls.OfType<Label>().Any(l=>l.Text.Contains("管理乙"));
                    d.Close();
                }));
                typeof(Control).GetMethod("OnKeyDown",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(second,[args]);
                DesktopTests.Check(target&&args.SuppressKeyPress&&Clean()&&second.Focused,$"{keyCode} opens only the focused show and returns without selection");
            }
            Message shortcut=default;ProcessCmdKey(ref shortcut,Keys.Control|Keys.A);
            SelectAllShelf(true);InvertShelfSelection();PickPoster(second,Keys.Control);PickPoster(second,Keys.Shift);
            DesktopTests.Check(Clean(),"normal library ignores selection shortcuts and modified selection gestures");
            var menu=second.ContextMenuStrip!;
            menu.Show(second,new Point(0,0));Application.DoEvents();
            Shot("req049-menu",menu);
            bool offered=ActionFor("9502","取消追番").Visible&&ActionFor("9502","仅此番下载计划…").Visible;
            menu.Close();Application.DoEvents();
            DesktopTests.Check(offered&&Clean(),"right-clicking a direct poster exposes both single-show actions without selection");
            bool kept=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                Shot("req049-unfollow",d);
                kept=Clean()&&!d.Controls.OfType<SwitchBox>().Single().Checked&&d.Controls.OfType<Label>().Any(l=>l.Text=="管理乙");
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="返回").PerformClick();
            }));
            ActionFor("9502","取消追番").PerformClick();Application.DoEvents();
            DesktopTests.Check(kept&&Clean()&&DirectStore.All.Count==3,"normal single unsubscribe defaults to keep and leaves no selection on return");
            CheckPlan(()=>ActionFor("9502","仅此番下载计划…").PerformClick(),"仅此番","管理乙");
            CheckPlan(planButton.PerformClick,"全部 3 部","管理甲","管理乙","管理丙");
            Pair("normal");

            manageButton.PerformClick();Application.DoEvents();
            DesktopTests.Check(managing&&manageButton.Text=="退出管理"&&picked.Count==0&&anchor==null&&
                manageActions.All(b=>b.Visible)&&shelfActions.All(b=>b.Visible)&&hints.Text=="批量管理 · 已选 0 部"&&
                selectAllShelf.Text=="全选"&&status.Text.Contains("批量管理"),
                "batch management enters with a cleared selection, its own row and a visible hint");
            DesktopTests.Check(shelf.Controls.OfType<Poster>().All(p=>!p.Picked),"entering batch management clears old poster marks");
            cancelSelected.PerformClick();Application.DoEvents();
            DesktopTests.Check(DirectStore.All.Count==3&&state.Jobs.Count==4&&status.Text=="请先选择要取消追番的番剧。",
                "empty batch unsubscribe asks for a selection and changes nothing");

            BeginInvoke((Action)(()=>{
                foreach(var dialog in OwnedForms.Where(f=>f.Visible&&f.Text=="选集播放").ToArray()){selectionDialogs++;dialog.Close();}
            }));
            Click(Card("9501"));Application.DoEvents();
            DesktopTests.Check(selectionDialogs==1&&picked.SetEquals(["9501"])&&Card("9501").Picked&&hints.Text=="批量管理 · 已选 1 部",
                "managing single click selects a card without opening playback");
            Click(Card("9502"));Application.DoEvents();
            Click(Card("9503"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9502","9503"])&&hints.Text=="批量管理 · 已选 3 部"&&selectionDialogs==1,
                "managing plain clicks multi-select cards");
            Click(Card("9502"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9503"]),"a second managing click toggles only that card off");
            Click(Card("4598"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9503","4598"]),"a local card can be selected with direct follows");

            search.Text="管理";Application.DoEvents();
            DesktopTests.Check(shelf.Controls.OfType<Poster>().Select(p=>p.Id).ToHashSet().SetEquals(["9501","9502","9503"])&&
                picked.SetEquals(["9501","9503"])&&!picked.Contains("4598")&&selectAllShelf.Text=="全选",
                "search narrows management cards and drops hidden selections");
            SelectDay(1);Application.DoEvents();
            DesktopTests.Check(shelf.Controls.OfType<Poster>().Select(p=>p.Id).ToHashSet().SetEquals(["9501"])&&
                picked.SetEquals(["9501"])&&selectAllShelf.Text=="取消全选",
                "weekday filter also drops hidden selections and recalculates select-all");
            SelectDay(-1);Application.DoEvents();
            Click(Card("9503"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9503"])&&selectAllShelf.Text=="全选",
                "restoring the weekday filter keeps only visible selections");
            selectAllShelf.PerformClick();Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9502","9503"])&&selectAllShelf.Text=="取消全选"&&!picked.Contains("4598")&&!picked.Contains("9504"),
                "select-all covers only currently filtered cards");
            selectAllShelf.PerformClick();Application.DoEvents();
            DesktopTests.Check(picked.Count==0&&selectAllShelf.Text=="全选","select-all clears when every filtered card is already selected");
            var filtered=ShelfPosters().ToArray();
            PickPoster(filtered[0],Keys.Control);PickPoster(filtered[^1],Keys.Shift);
            DesktopTests.Check(picked.SetEquals(filtered.Select(p=>p.Id)),"Ctrl and Shift select the visible range in management");
            SelectAllShelf(false);
            Message key=default;ProcessCmdKey(ref key,Keys.Control|Keys.A);Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9502","9503"])&&selectAllShelf.Text=="取消全选","Ctrl+A selects only the filtered cards");
            Click(Card("9501"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9502","9503"]),"clicking a selected card under a filter toggles it off");
            invertShelf.PerformClick();Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501"])&&hints.Text=="批量管理 · 已选 1 部","invert flips the current filtered selection");
            search.Clear();Application.DoEvents();
            DesktopTests.Check(selectAllShelf.Text=="全选"&&picked.SetEquals(["9501"]),"clearing the filter keeps only visible selections");
            invertShelf.PerformClick();Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9502","9503","9504","4598"]),"invert across the full shelf includes local and Mikan cards");
            Click(Card("9502"));Click(Card("9503"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9504","4598"]),"only local and non-direct cards remain selected");
            cancelSelected.PerformClick();Application.DoEvents();
            DesktopTests.Check(DirectStore.All.Count==3&&state.Jobs.Count==4&&
                status.Text=="未取消追番 · 1 部本地视频不是追番订阅；1 部不是直连追番，未处理。"&&
                picked.SetEquals(["9504","4598"]),
                "batch unsubscribe with only skipped cards reports both reasons without changing data");
            Click(Card("9502"));Click(Card("9501"));Click(Card("9504"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9501","9502","4598"]),"management selection can mix direct, local and Mikan cards");
            DesktopTests.Check(manageActions.All(b=>ClientRectangle.Contains(b.Bounds))&&
                manageActions.Zip(manageActions.Skip(1),(a,b)=>!a.Bounds.IntersectsWith(b.Bounds)).All(x=>x)&&
                !manageActions.Any(b=>b.Bounds.IntersectsWith(planButton.Bounds)||b.Bounds.IntersectsWith(manageButton.Bounds)||b.Bounds.IntersectsWith(shelfActions[2].Bounds)),
                "management actions fit the bottom toolbar without overlapping");
            CheckPlan(planButton.PerformClick,"已选 2 部","管理甲","管理乙");
            CheckPlan(()=>ActionFor("9503","仅此番下载计划…").PerformClick(),"仅此番","管理丙");
            Pair("manage");
            Shot("req046-manage-light");
            SetTheme(true);Application.DoEvents();Shot("req046-manage-dark");SetTheme(false);Application.DoEvents();
            var originalSize=ClientSize;
            ClientSize=new Size(LogicalToDeviceUnits(MinWidth),LogicalToDeviceUnits(MinHeight));Application.DoEvents();
            DesktopTests.Check(manageActions.All(b=>ClientRectangle.Contains(b.Bounds))&&
                manageActions.Zip(manageActions.Skip(1),(a,b)=>!a.Bounds.IntersectsWith(b.Bounds)).All(x=>x)&&
                !manageActions.Any(b=>b.Bounds.IntersectsWith(planButton.Bounds)||b.Bounds.IntersectsWith(manageButton.Bounds)||b.Bounds.IntersectsWith(shelfActions[2].Bounds)),
                "management actions stay inside and non-overlapping at the minimum window size");
            ClientSize=originalSize;Application.DoEvents();

            // A right-click single cancel inside batch mode must not discard the
            // multi-selection when the user backs out of the dialog.
            var singleMenu=Card("9501").ContextMenuStrip!;
            singleMenu.Show(Card("9501"),new Point(0,0));Application.DoEvents();
            var singleCancel=singleMenu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="取消追番");
            bool singleVisible=singleCancel.Visible&&singleCancel.Enabled;
            singleMenu.Close();Application.DoEvents();
            DesktopTests.Check(singleVisible,"a direct card inside management mode keeps single unsubscribe in its context menu");
            bool singleCancelled=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                singleCancelled=d.Controls.OfType<Label>().Any(l=>l.Text=="取消所选 1 部追番？");
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="返回").PerformClick();
            }));
            singleCancel.PerformClick();
            Application.DoEvents();
            DesktopTests.Check(singleCancelled&&picked.SetEquals(["9501","9502","4598"])&&DirectStore.All.Count==3,
                "a right-click single cancel inside management mode leaves the multi-selection untouched");

            int batchDialogs=0;bool batchChecked=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                batchDialogs++;
                var labels=d.Controls.OfType<Label>().Select(l=>l.Text).ToArray();
                var buttons=d.Controls.OfType<SoftButton>().ToArray();
                var back=buttons.Single(x=>x.Text=="返回");
                batchChecked=labels.Any(t=>t=="取消所选 2 部追番？")&&
                    labels.Any(t=>t.Contains("管理甲")&&t.Contains("管理乙")&&!t.Contains("管理丙"))&&
                    labels.Any(t=>t=="只取消追番，已有任务和文件会保留。")&&labels.Any(t=>t=="另有 1 项未处理，将保留。")&&
                    !d.Controls.OfType<CheckBox>().Any()&&d.AcceptButton==back&&d.CancelButton==back&&d.ActiveControl==back;
                using var shot=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(shot,new Rectangle(0,0,d.Width,d.Height));shot.Save("req046-confirm.png",ImageFormat.Png);
                buttons.Single(x=>x.Text=="取消追番").PerformClick();
            }));
            cancelSelected.PerformClick();
            for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(batchDialogs==1&&batchChecked,"batch confirmation lists direct targets, keeps downloads and names skipped cards");
            DesktopTests.Check(DirectStore.All.Count==1&&DirectStore.All.ContainsKey("9503")&&
                state.Jobs.Count==4&&state.Jobs.ContainsKey("9501-1")&&state.Jobs.ContainsKey("9502-1")&&
                state.Jobs.ContainsKey("4598-1")&&state.Jobs.ContainsKey("9504-1")&&
                File.Exists(Path.Combine(dirA,"01.mkv"))&&File.Exists(Path.Combine(dirB,"01.mkv"))&&File.Exists(Path.Combine(dirLocal,"01.mkv"))&&
                tasks.Count==2&&tasks[hashA].progress==0.25&&tasks[hashB].progress==0.50,
                "batch unsubscribe removes only the two selected direct follows and leaves tasks and files untouched");
            DesktopTests.Check(state.DirectAddIntents.Count==1&&state.DirectAddIntents.ContainsKey("9503-2")&&
                prefs.LatestOnly.SetEquals(["9503"])&&prefs.ManualThrough.Count==1&&prefs.ManualThrough["9503"]==9&&prefs.Requested.SetEquals(["9503-2"]),
                "batch unsubscribe clears intents and follow preferences only for the cancelled shows");
            var persistedState=State.Read();var persistedPrefs=LibraryPrefs.Read();
            DesktopTests.Check(persistedState.DirectAddIntents.Count==1&&persistedState.DirectAddIntents.ContainsKey("9503-2")&&
                persistedPrefs.LatestOnly.SetEquals(["9503"])&&persistedPrefs.ManualThrough.Count==1&&persistedPrefs.ManualThrough["9503"]==9&&
                persistedPrefs.Requested.SetEquals(["9503-2"])&&
                File.Exists("direct-subs.json")&&File.ReadAllText("direct-subs.json").Contains("9503")&&!File.ReadAllText("direct-subs.json").Contains("9501"),
                "batch unsubscribe persistence keeps the untouched show's follow data");
            DesktopTests.Check(picked.SetEquals(["4598"])&&hints.Text=="批量管理 · 已选 1 部"&&
                status.Text=="已取消 2 部追番 · 已有任务和文件保留 · 未处理：1 部本地视频不是追番订阅。",
                "batch unsubscribe leaves skipped cards selected and reports exactly what was skipped");

            manageButton.PerformClick();Application.DoEvents();
            DesktopTests.Check(!managing&&manageButton.Text=="批量管理"&&picked.Count==0&&hints.Text==""&&
                manageActions.All(b=>!b.Visible)&&status.Text=="已退出批量管理。",
                "exit management restores the normal library toolbar and clears the selection");

            Pair("exit");
            prefs.MikanEnabled=true;UpdateShelf();Application.DoEvents();
            bool scopedDownload=false;
            using(var watch=new System.Windows.Forms.Timer{Interval=30}){
                watch.Tick+=(_,_)=>{
                    if(OwnedForms.FirstOrDefault(f=>f.Visible&&f.Text=="选集下载") is not {} d)return;
                    watch.Stop();
                    Shot("req049-mikan",d);
                    var rows=d.Controls.OfType<ListView>().Single().Items;
                    scopedDownload=Clean()&&rows.Count==1&&rows[0].Tag is Episode {Id:"9504"}&&
                        d.Controls.OfType<ComboBox>().Single().Items.Count==1;
                    d.Close();
                };
                BeginInvoke((Action)(()=>{
                    var player=OwnedForms.Single(f=>f.Visible&&f.Text=="选集播放");
                    watch.Start();
                    var pick=player.Controls.OfType<SoftButton>().Single(b=>b.Text=="选集下载");
                    DesktopTests.Check(pick.Enabled,"REQ-086 Mikan picker does not depend on direct feed availability");
                    pick.PerformClick();
                }));
                Click(Card("9504"));Application.DoEvents();
            }
            DesktopTests.Check(scopedDownload&&Clean(),"Mikan playback to episode download keeps only the opened show without selecting it");
            var mikanMenu=Card("9504").ContextMenuStrip!;
            mikanMenu.Show(Card("9504"),new Point(0,0));Application.DoEvents();
            var cancelMikan=mikanMenu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="取消追番");
            bool mikanCancelVisible=cancelMikan.Visible&&cancelMikan.Enabled;
            mikanMenu.Close();Application.DoEvents();
            DesktopTests.Check(mikanCancelVisible,"a Mikan-tracked card keeps single unsubscribe in its context menu");
            bool mikanDialog=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="退订");
                mikanDialog=Clean()&&d.Controls.OfType<ComboBox>().Single().Items.Count==1;d.Close();
            }));
            cancelMikan.PerformClick();
            for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(mikanDialog&&Clean()&&state.Jobs.ContainsKey("9504-1")&&DirectStore.All.Count==1,
                "Mikan single unsubscribe keeps the existing guided dialog and requires confirmation");

            manageButton.PerformClick();Application.DoEvents();
            Click(Card("9503"));Click(Card("9504"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9503","9504"]),"management selection can mix direct and Mikan follows");
            mikanMenu.Show(Card("9504"),new Point(0,0));Application.DoEvents();
            var cancelMikanAgain=mikanMenu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="取消追番");
            mikanMenu.Close();Application.DoEvents();
            bool mikanManageDialog=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="退订");
                mikanManageDialog=true;d.Close();
            }));
            cancelMikanAgain.PerformClick();
            for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(mikanManageDialog&&picked.SetEquals(["9503","9504"])&&DirectStore.All.Count==1,
                "a right-click Mikan unsubscribe inside management mode leaves the multi-selection untouched");
            bool skipDialog=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                var labels=d.Controls.OfType<Label>().Select(l=>l.Text).ToArray();
                skipDialog=labels.Any(t=>t=="取消所选 1 部追番？")&&
                    labels.Any(t=>t.Contains("管理丙")&&!t.Contains("蜜柑番剧"))&&labels.Any(t=>t=="另有 1 项未处理，将保留。");
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消追番").PerformClick();
            }));
            cancelSelected.PerformClick();
            for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(skipDialog&&DirectStore.All.Count==0&&state.Jobs.Count==4&&state.Jobs.ContainsKey("9504-1")&&
                picked.SetEquals(["9504"])&&
                status.Text=="已取消 1 部追番 · 已有任务和文件保留 · 未处理：1 部非直连追番需在卡片右键菜单逐一取消。",
                "batch unsubscribe skips Mikan follows with per-show guidance and keeps them selected");

            DirectStore.All["9505"]=new(){Id="9505",Title="回滚番",Baseline=1};
            DirectStore.Save();UpdateShelf();Application.DoEvents();
            Click(Card("9504"));Click(Card("9505"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9505"]),"rollback fixture selects only the new direct follow");
            bool failureDialog=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                failureDialog=d.Controls.OfType<Label>().Any(l=>l.Text=="取消所选 1 部追番？");
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消追番").PerformClick();
            }));
            using(var hold=new FileStream("direct-subs.json",FileMode.Open,FileAccess.Read,FileShare.None)){
                cancelSelected.PerformClick();
                for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
                Application.DoEvents();
                DesktopTests.Check(failureDialog&&DirectStore.All.ContainsKey("9505")&&picked.SetEquals(["9505"])&&
                    status.Text.StartsWith("取消追番失败")&&DirectStore.All.Count==1,
                    "a failed subscription save rolls every selected follow back and reports the failure");
            }

            DirectStore.All["9506"]=new(){Id="9506",Title="清理番",Baseline=1};
            var rel6=new DirectRelease("NYAA","清理番 第 2 集",new string('8',40),"","",2,300,100,5);
            state.DirectAddIntents["9506-2"]=new("9506-2","9506","清理番",rel6,Path.Combine(root,Feed.FolderName("清理番")),JobOrigin.AutoFollow,false,false,false,false,false);
            DirectStore.Save();state.Save();UpdateShelf();Application.DoEvents();
            Click(Card("9505"));Click(Card("9506"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9506"]),"partial-cleanup fixture selects the follow with a pending intent");
            bool partialDialog=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(f=>f.Visible&&f.Text=="取消追番");
                partialDialog=d.Controls.OfType<Label>().Any(l=>l.Text=="取消所选 1 部追番？");
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消追番").PerformClick();
            }));
            using(var hold=new FileStream("state.json",FileMode.Open,FileAccess.Read,FileShare.None)){
                cancelSelected.PerformClick();
                for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
                Application.DoEvents();
                DesktopTests.Check(partialDialog&&!DirectStore.All.ContainsKey("9506")&&!picked.Contains("9506")&&
                    state.DirectAddIntents.ContainsKey("9506-2")&&status.Text.StartsWith("已取消 1 部追番，清理未完成")&&
                    File.Exists("direct-subs.json")&&!File.ReadAllText("direct-subs.json").Contains("9506"),
                    "a cleanup failure after saving reports partial success and keeps the pending intent for retry");
            }

            Click(Card("9505"));Application.DoEvents();
            DesktopTests.Check(picked.SetEquals(["9505"]),"wait fixture selects the pending direct follow");
            directWorking=true;
            cancelSelected.PerformClick();
            DesktopTests.Check(status.Text=="正在刷新任务，请稍候…"&&!working,
                "batch unsubscribe waits for task refresh before validating");
            picked.Clear();picked.Add("9504");anchor=null;UpdateShelf();
            directWorking=false;
            for(int i=0;i<300&&status.Text!="追番列表已变化，请重新选择。";i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(status.Text=="追番列表已变化，请重新选择。"&&!working&&DirectStore.All.ContainsKey("9505")&&
                !OwnedForms.Any(f=>f.Visible&&f.Text=="取消追番"),
                "a selection change while waiting cancels the batch request without opening a dialog");

            search.Text="管理";Application.DoEvents();
            DesktopTests.Check(shelf.Controls.OfType<Poster>().Count()==2&&managing,"search still narrows cards in management mode");
            Message escape=default;
            ProcessCmdKey(ref escape,Keys.Escape);
            DesktopTests.Check(search.Text.Length==0&&managing,"first escape in management mode only clears the search");
            ProcessCmdKey(ref escape,Keys.Escape);
            DesktopTests.Check(!managing&&picked.Count==0&&manageButton.Text=="批量管理"&&manageActions.All(b=>!b.Visible)&&
                hints.Text==""&&status.Text=="已退出批量管理。","second escape exits management and clears the selection");

            manageButton.PerformClick();Application.DoEvents();
            Click(Card("9501"));Application.DoEvents();
            DesktopTests.Check(managing&&picked.SetEquals(["9501"]),"management can be re-entered after leaving");
            Switch(false);Application.DoEvents();
            DesktopTests.Check(!managing&&picked.Count==0&&manageActions.All(b=>!b.Visible)&&manageButton.Text=="批量管理",
                "switching pages exits management and clears the selection");
            Switch(true);SelectSeason(0);SelectDay(-1);Application.DoEvents();
            DesktopTests.Check(!managing&&hints.Text==""&&shelf.Controls.OfType<Poster>().All(p=>!p.Picked),
                "returning to the library is back in normal mode");
            bool waitingOpened=false;
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Text=="选集播放");
                waitingOpened=dialog.Controls.OfType<SoftButton>().Any(b=>b.Name=="detailSync"&&b.Text=="同步本番")&&
                    dialog.Controls.OfType<ShelfPanel>().Single().Controls.Count==0;
                dialog.Close();
            }));
            Click(Card("9505"));Application.DoEvents();
            DesktopTests.Check(Clean()&&waitingOpened,
                "exiting management opens details even for a waiting show");
        }finally{
            directWorking=false;
            if(managing){managing=false;manageButton.Text="批量管理";}
            picked.Clear();anchor=null;search.Clear();
            state.Jobs.Clear();foreach(var saved in savedJobs)state.Jobs[saved.Key]=saved.Value;
            state.Blocked.Clear();foreach(var blocked in savedBlocked)state.Blocked.Add(blocked);
            state.DirectAddIntents.Clear();foreach(var saved in savedIntents)state.DirectAddIntents[saved.Key]=saved.Value;
            DirectPlanStore.Data.ShowOrder=savedOrder;
            DirectStore.All.Clear();foreach(var saved in savedDirect)DirectStore.All[saved.Key]=saved.Value;
            tasks.Clear();foreach(var saved in savedTasks)tasks[saved.Key]=saved.Value;
            prefs.LatestOnly.Clear();prefs.LatestOnly.UnionWith(savedLatest);
            prefs.ManualThrough.Clear();foreach(var saved in savedManual)prefs.ManualThrough[saved.Key]=saved.Value;
            prefs.Requested.Clear();prefs.Requested.UnionWith(savedRequested);
            prefs.Resume.Clear();prefs.Resume.UnionWith(savedResume);
            prefs.MikanEnabled=savedMikan;
            shelfSeason=savedSeason;shelfDay=savedDay;
            try{state.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
            try{DirectStore.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
            try{prefs.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
            foreach(var dir in new[]{dirA,dirB,dirLocal}){
                try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            Hide();
        }
    }
}
