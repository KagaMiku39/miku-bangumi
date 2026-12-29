using System.Runtime.InteropServices;
using System.Text;

partial class Desk {
    delegate bool EnumThreadDelegate(IntPtr hwnd,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint threadId,EnumThreadDelegate callback,IntPtr lParam);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd,StringBuilder text,int max);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam);
    // A regression in the play selector must fail the test instead of waiting on
    // a modal message box forever. Only a visible standard dialog is dismissed.
    static IntPtr ThreadMessageBox(){
        IntPtr found=IntPtr.Zero;
        EnumThreadWindows(GetCurrentThreadId(),(hwnd,_)=>{
            var name=new StringBuilder(64);GetClassNameW(hwnd,name,name.Capacity);
            if(name.ToString()=="#32770"&&IsWindowVisible(hwnd)){found=hwnd;return false;}
            return true;
        },IntPtr.Zero);
        return found;
    }
    internal void ExerciseLocalLibraryBoundary(){
        bool previousMikan=prefs.MikanEnabled;
        var savedJobs=state.Jobs.Values.ToArray();var savedBlocked=state.Blocked.ToArray();
        var savedDirect=DirectStore.All.ToDictionary(p=>p.Key,p=>p.Value);
        var savedTasks=tasks.ToDictionary(p=>p.Key,p=>p.Value);
        string root=Host.Root;
        string aDir=Path.Combine(root,"本地甲"),bDir=Path.Combine(root,"本地乙"),boundaryDir=Path.Combine(root,"本地边界"),recycleDir=Path.Combine(root,"回收甲");
        string legacyDir=Path.Combine(root,"旧式本地"),directDir=Path.Combine(root,"直连边界");
        try{
            state.Jobs.Clear();state.Blocked.Clear();DirectStore.All.Clear();tasks.Clear();picked.Clear();anchor=null;search.Clear();
            foreach(var d in new[]{aDir,bDir,boundaryDir,recycleDir})Directory.CreateDirectory(d);
            File.WriteAllBytes(Path.Combine(aDir,"01.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(bDir,"05.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(boundaryDir,"01.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(recycleDir,"01.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(recycleDir,"02.mkv"),[1,2,3]);
            File.WriteAllBytes(Path.Combine(root,"散放.mkv"),[1,2,3]);
            ShowInTaskbar=false;Opacity=0;Show();Switch(true);
            void Rescan(){
                var job=ScanLocalAnime();
                while(!job.IsCompleted){Application.DoEvents();Thread.Sleep(5);}
                job.GetAwaiter().GetResult();
            }
            Rescan();
            string idA=IdOf(state.Jobs.Values.First(j=>j.Local&&Same(j.Folder,aDir)).Key);
            string idB=IdOf(state.Jobs.Values.First(j=>j.Local&&Same(j.Folder,bDir)).Key);
            string idBoundary=IdOf(state.Jobs.Values.First(j=>j.Local&&Same(j.Folder,boundaryDir)).Key);
            string boundaryKey=state.Jobs.Values.First(j=>j.Local&&Same(j.Folder,boundaryDir)).Key;
            DesktopTests.Check(state.Jobs.Values.Any(j=>j.Local&&Same(j.Folder,root))&&state.Jobs.Values.Any(j=>j.Local&&Same(j.Folder,recycleDir)),
                "scan records a loose root video and the series folder next to it");

            // Play selector reached from multiple selected shows: a local row says 已下载
            // in the list, so choosing it must play instead of claiming it is incomplete.
            string played="";PreviewPlayback=file=>played=file;
            bool blocked=false;int ticks=0;
            using var watchdog=new System.Windows.Forms.Timer{Interval=200};
            watchdog.Tick+=(_,_)=>{
                ticks++;
                IntPtr box=ThreadMessageBox();
                if(box!=IntPtr.Zero){blocked=true;PostMessageW(box,0x0010,IntPtr.Zero,IntPtr.Zero);watchdog.Stop();}
                else if(ticks>60)watchdog.Stop();
            };
            picked.Clear();picked.Add(idA);picked.Add(idB);UpdateShelf();
            string expected=Path.Combine(aDir,"01.mkv");
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Visible&&f.Text=="播放");
                var list=dialog.Controls.OfType<ListView>().Single();
                var row=list.Items.Cast<ListViewItem>().Single(i=>i.Tag is Episode e&&e.Id==idA);
                list.SelectedItems.Clear();row.Selected=true;row.Focused=true;
                watchdog.Start();
                dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="播放所选").PerformClick();
                Application.DoEvents();
                if(dialog.Visible&&!dialog.IsDisposed)dialog.Close();
            }));
            OpenSelection(true);
            watchdog.Stop();watchdog.Dispose();PreviewPlayback=null;
            DesktopTests.Check(!blocked&&played==expected,"multi-show play selector plays a local video marked completed in the list");

            // A loose root video is not a peer of an unrelated series folder, so it must
            // not silently disable recycling for that folder; its sibling stays protected.
            var folderJobs=state.Jobs.Values.Where(j=>j.Local&&Same(j.Folder,recycleDir)).OrderBy(j=>j.FileName).ToArray();
            var folderFirst=folderJobs.Single(j=>j.FileName=="01.mkv");
            var prior=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            Task<List<RecycleBatch>> pending;
            try{pending=ReadManifests([folderFirst]);pending.GetAwaiter().GetResult();}
            finally{SynchronizationContext.SetSynchronizationContext(prior);}
            var only=pending.Result;
            DesktopTests.Check(only.Count==1&&Same(only[0].Folder,recycleDir)&&only[0].Files.SequenceEqual(["01.mkv"])&&
                only[0].Protected.Contains("02.mkv")&&!only[0].Files.Contains("散放.mkv")&&!only[0].Protected.Contains("散放.mkv"),
                "a loose root video does not block recycling a series folder and its sibling stays protected");
            DesktopTests.Check(only[0].Count==1&&only[0].Records.Length==1&&only[0].Records[0].SequenceEqual(["01.mkv"]),
                "each removed record keeps its own manifest for recycling verification");
            DesktopTests.Check(only[0].Verified([Path.Combine(recycleDir,"01.mkv")])==1&&only[0].Verified([Path.Combine(recycleDir,"02.mkv")])==0,
                "manifest verification counts a record only when its own file moved");

            // A scanned folder is a library record, not a subscription: it must not enter
            // the Mikan unsubscribe dialog; the normal toolbar now exposes batch management
            // instead of a single unsubscribe action.
            picked.Clear();picked.Add(idBoundary);UpdateShelf();
            DesktopTests.Check(!Shows().ContainsKey(idBoundary),"local folder card is not offered as a subscription");
            DesktopTests.Check(shelfActions[1].Text=="批量管理"&&!shelfActions.Any(b=>b.Text=="取消追番"),
                "normal library toolbar opens batch management instead of a single unsubscribe action");
            prefs.MikanEnabled=true;
            bool offered=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.FirstOrDefault(x=>x.Visible&&(x.Text=="退订"||x.Text=="取消追番"));
                if(d!=null){offered=true;d.Close();}
            }));
            Unsubscribe();
            for(int i=0;i<100&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(!offered&&status.Text.Contains("本地视频不是追番订阅")&&state.Jobs.ContainsKey(boundaryKey)&&File.Exists(Path.Combine(boundaryDir,"01.mkv")),
                "local folder unsubscribe is rejected with guidance and keeps records and files");

            // A real tracked show picked together with a folder card still opens the Mikan
            // dialog for that show only.
            string normalKey="9301-1";
            state.Jobs[normalKey]=new(normalKey,"测试边界番",1,"剧集 1",new string('e',40),Path.Combine(root,"测试边界番"));
            picked.Clear();picked.Add(idBoundary);picked.Add("9301");UpdateShelf();
            DesktopTests.Check(Shows().ContainsKey("9301"),"a real subscription remains cancellable next to a local folder");
            string shown="";bool opened=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(x=>x.Visible&&x.Text=="退订");
                shown=d.Controls.OfType<ComboBox>().Single().SelectedItem?.ToString()??"";
                opened=true;d.Close();
            }));
            Unsubscribe();
            for(int i=0;i<100&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(opened&&shown=="测试边界番","mixed selection opens unsubscribe for the tracked show and preselects it");
            DesktopTests.Check(state.Jobs.ContainsKey(normalKey)&&state.Jobs.ContainsKey(boundaryKey),"closing the follow dialog changes nothing");
            state.Jobs.Remove(normalKey);

            // Older scans kept a Mikan id for a local folder. Those records are still
            // library videos, not subscriptions, and must follow the same boundary.
            Directory.CreateDirectory(legacyDir);File.WriteAllBytes(Path.Combine(legacyDir,"01.mkv"),[1,2,3]);
            string legacyKey="4599-1";
            state.Jobs[legacyKey]=new(legacyKey,"旧式本地",1,"旧式剧集",new string('f',40),legacyDir,Local:true,FileName:"01.mkv");
            picked.Clear();picked.Add("4599");UpdateShelf();
            DesktopTests.Check(!Shows().ContainsKey("4599"),"an older local record with a Mikan id is not offered as a subscription");
            bool legacyOffered=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.FirstOrDefault(x=>x.Visible&&(x.Text=="退订"||x.Text=="取消追番"));
                if(d!=null){legacyOffered=true;d.Close();}
            }));
            Unsubscribe();
            for(int i=0;i<100&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(!legacyOffered&&status.Text.Contains("本地视频不是追番订阅")&&state.Jobs.ContainsKey(legacyKey)&&File.Exists(Path.Combine(legacyDir,"01.mkv")),
                "an older local record is rejected as a subscription and keeps its record and file");

            // A folder card plus a direct subscription: only the direct subscription is
            // targeted, the folder card is ignored and nothing is removed on cancel.
            string directDirKey="9302";
            Directory.CreateDirectory(directDir);File.WriteAllBytes(Path.Combine(directDir,"01.mkv"),[1,2,3]);
            DirectStore.All[directDirKey]=new(){Id=directDirKey,Title="直连边界",Baseline=1};
            string directKey="9302-1";
            state.Jobs[directKey]=new(directKey,"直连边界",1,"直连剧集",new string('c',40),directDir);
            picked.Clear();picked.Add(idBoundary);picked.Add(directDirKey);UpdateShelf();
            string directScope="";bool directOpened=false;
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(x=>x.Visible&&x.Text=="取消追番");
                var labels=d.Controls.OfType<Label>().Select(l=>l.Text).ToArray();
                directScope=labels.Any(t=>t.Contains("取消所选 1 部追番"))&&labels.Any(t=>t.Contains("直连边界"))&&!labels.Any(t=>t.Contains("本地边界"))
                    &&d.Controls.OfType<CheckBox>().Single().Text.Contains("1 项")?"direct":"other";
                directOpened=true;
                d.Controls.OfType<SoftButton>().Single(b=>b.Text=="返回").PerformClick();
            }));
            Unsubscribe();
            for(int i=0;i<100&&working;i++){Application.DoEvents();Thread.Sleep(10);}
            Application.DoEvents();
            DesktopTests.Check(directOpened&&directScope=="direct","a folder card next to a direct subscription targets only the direct follow");
            DesktopTests.Check(DirectStore.All.ContainsKey(directDirKey)&&state.Jobs.ContainsKey(directKey)&&state.Jobs.ContainsKey(boundaryKey),
                "cancelling the direct follow dialog keeps the subscription and both shows");
            DirectStore.All.Remove(directDirKey);state.Jobs.Remove(directKey);

            // The all-shows download picker keeps the local-video guidance when the
            // only remaining records are local library videos.
            picked.Clear();jobPicked.Clear();search.Clear();Switch(false);SelectJobs(false);
            OpenSelection(false);
            DesktopTests.Check(status.Text=="本地已下载的番剧不在选集下载中，点击封面即可播放。",
                "download picker keeps the local-video guidance when only local records exist");
        }finally{
            state.Jobs.Clear();foreach(var saved in savedJobs)state.Jobs[saved.Key]=saved;
            state.Blocked.Clear();foreach(var blockedId in savedBlocked)state.Blocked.Add(blockedId);
            DirectStore.All.Clear();foreach(var pair in savedDirect)DirectStore.All[pair.Key]=pair.Value;
            try{state.Save();}catch(IOException){}
            tasks.Clear();foreach(var pair in savedTasks)tasks[pair.Key]=pair.Value;
            picked.Clear();anchor=null;
            prefs.MikanEnabled=previousMikan;
            try{prefs.Save();}catch(IOException){}
            foreach(var d in new[]{aDir,bDir,boundaryDir,recycleDir,legacyDir,directDir}){
                try{if(Directory.Exists(d))Directory.Delete(d,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            try{File.Delete(Path.Combine(root,"散放.mkv"));}catch(IOException){}
            Hide();
        }
    }
    internal void ExerciseRecycleAccounting(){
        string folder=Path.Combine(Host.Root,"回收乙");Directory.CreateDirectory(folder);
        string one=Path.Combine(folder,"01.mkv"),two=Path.Combine(folder,"02.mkv");
        File.WriteAllBytes(one,[1]);File.WriteAllBytes(two,[2]);
        try{
            var batch=new RecycleBatch(folder,new[]{"01.mkv","02.mkv"},[],2,new[]{new[]{"01.mkv"},new[]{"02.mkv"}});
            DesktopTests.Check(batch.Verified([one])==1,"only records whose own file was recycled are verified");
            DesktopTests.Check(batch.Verified([one,two])==2,"all matched records are verified");
            DesktopTests.Check(batch.Verified([])==0,"a batch with no moved file verifies nothing");
            var nested=new RecycleBatch(folder,new[]{"sub/01.mkv","sub/01.ass"},[],1,new[]{new[]{"sub/01.mkv","sub/01.ass"}});
            string partialFile=Path.Combine(folder,"sub","01.mkv");
            DesktopTests.Check(nested.Verified([partialFile])==0,"a record with a missing companion file stays unverified");
            var partial=new RecycleBatch(folder,new[]{"03.mkv"},[],1,new[]{new[]{"03.mkv"}});
            DesktopTests.Check(partial.Verified([Path.Combine(folder,"03.mkv.!qB")])==1,"an in-progress file matches its original name");
            var noManifest=new RecycleBatch(folder,new[]{"04.mkv"},[],2,new[]{new[]{"04.mkv"},Array.Empty<string>()});
            DesktopTests.Check(noManifest.Verified([Path.Combine(folder,"04.mkv")])==1,"a task without a readable manifest is not verified by another record");
            DesktopTests.Check(new Removal(2,2,1,1).Summary()=="已移除 2 项 · 回收 1 个文件 · 1 项未回收","partial recycle feedback names the unrecycled item");
        }finally{try{Directory.Delete(folder,true);}catch(IOException){}}
    }
}
