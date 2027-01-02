partial class Desk {
    internal static void CheckRecovery(){
        var saved=new State{DownloadsPaused=true};
        var job=new Job("861000000-1","示例番剧",1,"第 01 集",new string('a',40),Path.Combine(Host.Root,"示例番剧"));
        saved.Jobs[job.Key]=job;
        saved.Save();var preferences=new LibraryPrefs();preferences.Save();preferences.Save();
        DesktopTests.Check(File.Exists("state.json.bak")&&File.Exists("library.json.bak"),"both backups seeded");
        File.WriteAllText("state.json","{");
        File.WriteAllText("library.json","{");
        using var d=new Desk(false,true);
        d.ShowInTaskbar=false;d.Opacity=0;d.Show();d.viewChecked=true;d.Switch(false);
        var row=d.jobs.Items[job.Hash]!;
        DesktopTests.Check(d.Text.Contains("从备份恢复任务和偏好")&&d.status.Text.Contains("下载文件需另行核对")&&row.SubItems[2].Text.Contains("未启动"),"backup and offline");
        void Shot(string name){
            d.ArrangeWindow();d.Render();Application.DoEvents();
            using var shot=new Bitmap(d.Width,d.Height);
            d.DrawToBitmap(shot,new Rectangle(Point.Empty,d.Size));
            shot.Save($"{name}-{d.DeviceDpi}.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        Shot("offline");
        var t=new Transfer(job.Hash,job.Name,"stoppedUP",1,0,"",job.Folder,0);
        void Phase(string phase,double progress){
            d.tasks[job.Hash]=t with{state=phase,progress=progress};d.Render();
        }
        d.state.DownloadsPaused=false;d.pausePending=false;
        Phase("stoppedUP",1);Phase("checkingDL",0);Phase("stoppedDL",0);
        DesktopTests.Check(row.SubItems[2].Text.Contains("核对")&&row.ToolTipText.Contains("移回"),"zero after recheck");
        d.busy=true;d.status.Text="处理中";row.Selected=true;
        DesktopTests.Check(d.status.Text=="处理中","keep busy feedback");
        d.busy=false;d.UpdateSelection();
        DesktopTests.Check(d.status.Text.Contains("可能重下"),"show delayed selection hint");
        Shot("stopped");
        Phase("missingFiles",1);
        DesktopTests.Check(row.SubItems[2].Text.Contains("文件缺失 · 原 100%")&&d.status.Text.Contains("校验")&&!d.jobActions[1].Enabled,"missing overrides completion");
        d.filter=3;
        DesktopTests.Check(!d.Match(job)&&d.summary.Text.Contains("完成 0"),"missing is not completed");
        d.filter=0;
        Shot("missing");
        Phase("pausedDL",.3);
        DesktopTests.Check(row.ToolTipText==""&&!d.status.Text.Contains("校验")&&row.SubItems[2].Text=="单独暂停","clear stale guidance");
        var other=job with{Key="861000000-2",Hash=new string('b',40),Episode=2};
        d.state.Jobs[other.Key]=other;
        d.tasks[other.Hash]=t with{hash=other.Hash,state="missingFiles"};
        Phase("missingFiles",1);
        d.working=true;d.status.Text="处理中";
        d.jobPicked.Clear();d.jobPicked.Add(other.Hash);d.ApplyJobSelection();
        d.working=false;d.UpdateSelection();
        DesktopTests.Check(d.Selected() is [var selected]&&selected.Hash==other.Hash&&d.status.Text.Contains("校验"),"same guidance on another job");
        d.state.Save();d.prefs.Save();
        DesktopTests.Check(File.ReadAllText("state.json.corrupt")=="{"&&File.ReadAllText("library.json.corrupt")=="{","keep corrupt originals");
        File.WriteAllText("library.json","{");
        using var onlyPrefs=new Desk(false,true);
        DesktopTests.Check(onlyPrefs.status.Text=="已从备份恢复偏好","preferences alone do not imply missing files");
    }
}
