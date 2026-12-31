partial class Desk {
    internal static void ExerciseManualRecord(){
        string folder=Directory.CreateDirectory(Path.Combine(Host.Root,"手动任务")).FullName;
        var qb=new StreamingDeskQb{Hash=new string('f',40),Folder=folder,Name="[风铃] 示例番剧 - 24.mkv",Progress=1,State="stoppedUP"};
        using var http=new System.Net.Http.HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.clock.Stop();
        var old=new Job("2000000003-1","自定目录",1,"自定目录 · 1 集",qb.Hash,folder,Origin:JobOrigin.ManualMagnet);
        desk.state.Jobs.Clear();
        desk.state.Jobs[old.Key]=old;
        desk.tasks[qb.Hash]=qb.Row() with{save_path=folder+"other"};
        StreamPump(desk.RecordManualCompletion());
        DesktopTests.Check(desk.state.Jobs[old.Key]==old,"wrong folder cannot update manual file");
        desk.tasks[qb.Hash]=qb.Row();
        StreamPump(desk.RecordManualCompletion());
        var saved=State.Read().Jobs[old.Key];
        DesktopTests.Check(saved.FileName==qb.Name&&saved.Size==qb.FileSize&&saved.SelectedEpisode=="24"&&
            saved.Folder==folder&&saved.Name==old.Name&&qb.Starts+qb.Adds+qb.Stops==0,"manual metadata persists across restart without mutations");
        desk.state.Jobs[old.Key]=old with{Size=100,FileName=qb.Name};
        StreamPump(desk.RecordManualCompletion());
        var repaired=State.Read().Jobs[old.Key];
        DesktopTests.Check(repaired.ManualVideos is [var path]&&path==qb.Name&&repaired.Size==qb.FileSize,"legacy populated manual record gets manifest");
        desk.state.Jobs[old.Key]=repaired;
        StreamPump(desk.RecordManualCompletion());
        DesktopTests.Check(ReferenceEquals(repaired,desk.state.Jobs[old.Key]),"completed manifest skips repeat repair after restart");
    }
    internal void ExerciseNotices(){
        ShowInTaskbar=false;Opacity=0;Show();
        var old=new Job("2000000001-1","示例番剧 - 24",1,"示例番剧 - 24 · 1 集","sample","folder",Origin:JobOrigin.ManualMagnet);
        state.Jobs[old.Key]=old;
        SelectPage(Page.Downloads);
        DesktopTests.Check(jobs.Items[0].Text=="示例番剧"&&jobs.Items[0].SubItems[1].Text=="24","manual magnet - 24 must not display 01");
        DesktopTests.Check(SelectionNumber(["示例 S01E03.mkv","示例 S01E04.mkv"])=="合集"&&
            SelectionNumber(["示例 - 02.5.mkv"])=="2.5"&&SelectionNumber(["示例番剧 - 24 [1080p].mkv"])=="24","batch, half episode and release suffix");
        var half=old with{Key="2000000002-1",Hash="half",Name="[风铃] 示例番剧",SelectedEpisode="12.5",Title="[风铃] 示例番剧 - 12.5 [1080p]"};
        state.Jobs[half.Key]=half;
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);ArrangeWindow();Render();Application.DoEvents();
            DesktopTests.Check(jobs.Items[half.Hash]!.Text=="示例番剧"&&jobs.Items[half.Hash]!.SubItems[1].Text=="12.5","manual title and half episode");
            using var image=new Bitmap(Width,Height);
            DrawToBitmap(image,new Rectangle(Point.Empty,Size));
            image.Save($"manual-{dark}.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        state.Jobs.Remove(half.Key);
        var first=new Job("101-5","星空列车",5,"[纸飞机] 星空列车 - 05 [简中]","a","folder",Origin:JobOrigin.AutoFollow);
        var second=new Job("102-7","四月的风",7,"[风铃] 四月的风 - 07 [简日双语]","b","folder",Origin:JobOrigin.AutoFollow);
        foreach(var j in new[]{first,second}){
            state.Jobs[j.Key]=j;
            tasks[j.Hash]=new Transfer(j.Hash,j.Title,"queuedDL",0,0,"",j.Folder,100);
        }
        var past=first with{Key="103-4",Hash="past"};
        state.Jobs[past.Key]=past;
        tasks[past.Hash]=tasks[first.Hash] with{hash=past.Hash,state="stoppedUP",progress=1};
        ObserveTransfers();ObserveTransfers();
        DesktopTests.Check(history.Count==2&&pendingNotices.Count==0,"initial snapshot and repeat stay quiet");
        NewEpisode(first,"蜜柑");NewEpisode(second,"追番");NewEpisode(first,"蜜柑");
        DesktopTests.Check(history.Count==4,"duplicate sync is quiet");
        DesktopTests.Check(pendingNotices.Count==2,"multi-show batch");
        tasks[first.Hash]=tasks[first.Hash] with{state="downloading"};
        ObserveTransfers();
        tasks[first.Hash]=tasks[first.Hash] with{state="stoppedUP",progress=1};
        ObserveTransfers();ObserveTransfers();
        DesktopTests.Check(history.Count(n=>n.Status=="已完成")==1,"completion once");
        var dual=first with{Title="[纸飞机] 星空列车 - 05 [简日双语]",Hash="c"};
        EditionNotice(first,dual,"发现简日双语候选");EditionNotice(first,dual,"发现简日双语候选");
        DesktopTests.Check(history.Count(n=>n.Status.Contains("候选"))==1&&!history.Any(n=>n.Status.Contains("已升级")),"candidate not upgrade");
        EditionNotice(first,dual,"双语暂存中，原版可用");
        DesktopTests.Check(pendingNotices.Count==2&&pendingNotices.Values.All(x=>x.Status=="发现新集"),
            "downloads, completions, candidates and staging never create desktop alerts");
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);OpenUpdates();Application.DoEvents();
            using var shot=new Bitmap(noticeWindow!.Width,noticeWindow.Height);
            noticeWindow.DrawToBitmap(shot,noticeWindow.ClientRectangle);
            shot.Save(dark?"notice-dark.png":"notice-light.png",System.Drawing.Imaging.ImageFormat.Png);
            noticeWindow.Close();
        }
        search.Text="空结果";filter=3;
        void Click(ContextMenuStrip menu)=>menu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="追番动态").PerformClick();
        Click(tray.ContextMenuStrip!);Application.DoEvents();
        var opened=noticeWindow!;
        using var floating=new FloatWindow(Display,()=>{},updates:OpenUpdates);
        Click(floating.ContextMenuStrip!);Application.DoEvents();
        DesktopTests.Check(opened==noticeWindow&&opened.Visible&&!opened.Modal&&Enabled,"both menus share non-modal window");
        var toggle=opened.Controls.OfType<SwitchBox>().Single();
        DesktopTests.Check(toggle.Checked&&pendingNotices.Count>0,"notifications enabled by default");
        toggle.Checked=false;
        int count=history.Count;
        var selected=noticeList!.SelectedItem;
        Record(second,"已暂停","示例");
        Application.DoEvents();
        DesktopTests.Check(selected!=null&&ReferenceEquals(noticeList.SelectedItem,selected)&&noticeList.SelectedIndex==1,
            "inserting a newer notice keeps the selected first item and its target");
        DesktopTests.Check(!LibraryPrefs.Read().DesktopNotices&&pendingNotices.Count==0&&history.Count==count+1,
            "mute persists and clears queued balloons but keeps history");
        opened.Close();
        Click(floating.ContextMenuStrip!);Application.DoEvents();
        DesktopTests.Check(noticeWindow!=opened&&noticeWindow!.Visible,"floating menu reopens after close");
        toggle=noticeWindow!.Controls.OfType<SwitchBox>().Single();
        DesktopTests.Check(!toggle.Checked,"mute survives reopening");
        toggle.Checked=true;
        DesktopTests.Check(LibraryPrefs.Read().DesktopNotices&&pendingNotices.Count==0,"unmute never replays old events");
        noticeList!.SelectedItem=history.First(n=>n.Hash=="b");
        noticeWindow!.Controls.OfType<SoftButton>().Single(b=>b.Text=="定位到下载").PerformClick();
        Application.DoEvents();
        DesktopTests.Check(jobPicked.SetEquals(["b"]),"locates the selected download");
        tasks[second.Hash]=tasks[second.Hash] with{state="error"};
        ObserveTransfers();
        DesktopTests.Check(history[0].Status=="下载失败","failed episode identified");
        EditionNotice(first,dual,"已升级简日双语");
        DesktopTests.Check(pendingNotices.Count==1&&pendingNotices.Values.Single().Status=="已升级简日双语",
            "only verified bilingual upgrade surfaces after download failure");
        state.Jobs[first.Key]=dual;
        tasks[dual.Hash]=tasks[first.Hash] with{hash=dual.Hash};
        ObserveTransfers();
        DesktopTests.Check(history[0].Status=="已升级简日双语"&&history[0].Detail.Contains("→"),"final switch outranks duplicate completion");
        DirectStore.All["104"]=new(){Id="104",Title="长夜",Baseline=3,Dismissed=[4]};
        var before=state.Jobs.Keys.ToHashSet();
        foreach(int n in new[]{2,3,4,5}){
            string key="104-"+n;
            state.Jobs[key]=first with{Key=key,Hash=key,Episode=n,ReleaseSource="NYAA"};
        }
        CheckQuietUpdates();
        int total=history.Count;
        NotifyFollow(before);NotifyFollow(before);
        DesktopTests.Check(history.Count==total+1&&history[0].Key=="104-5"&&history[0].Detail.Contains("NYAA"),"source retained; baseline and dismissed excluded");
    }
}
