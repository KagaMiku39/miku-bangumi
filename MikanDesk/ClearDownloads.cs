partial class Desk {
    async Task ClearCompletedDownloads(){
        // A background status poll may be in flight when the user clicks. Wait
        // briefly instead of silently ignoring the click.
        for(int i=0;i<30&&(working||busy||directWorking||directPlanning||switchRunning);i++)await Task.Delay(500);
        if(working||busy||directWorking||directPlanning||switchRunning){status.Text="正在刷新状态，请稍后再点「清空下载」。";return;}
        bool wasWorking=working;working=true;
        try{
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            var done=state.Jobs.Values.Where(j=>j.Local||tasks.TryGetValue(j.Hash,out var t)&&t.progress>=1).ToArray();
            if(done.Length==0){status.Text="没有已完成的下载可以清空。";return;}
            var answer=MessageBox.Show(this,
                $"已完成 {done.Length} 项。\n\n「是」：只清空已完成记录，保留视频文件。\n「否」：清空已完成任务，并把视频移到回收站（之后还会确认一次）。\n「取消」：什么也不做。\n\n正在下载、已暂停、校验中的任务不会清理。",
                "清空下载",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
            if(answer==DialogResult.Cancel)return;
            if(answer==DialogResult.No&&MessageBox.Show(this,
                "将把以下已完成任务的视频移到回收站：\n\n"+string.Join("\n",done.Take(6).Select(j=>j.Name+" 第 "+j.Episode+" 集"))+
                (done.Length>6?$"\n… 等 {done.Length} 项":"")+"\n\n正在下载/暂停任务不动，不做永久删除。继续？",
                "确认移到回收站",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            var remove=new List<Job>();var skipped=0;
            if(answer==DialogResult.No){
                foreach(var j in done){
                    try{
                        if(state.Jobs.Values.Count(x=>x!=j&&DirectSwitchFiles.Same(x.Folder,j.Folder))>0){skipped++;continue;}
                        var files=j.Local?new[]{j.FileName}:await client.Files(j.Hash);
                        if(files.Length==0){skipped++;continue;}
                        Recycling.Send(j.Folder,files);remove.Add(j);
                    }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException){skipped++;}
                }
            }else remove.AddRange(done);
            var hashes=remove.Where(j=>!j.Local).Select(j=>j.Hash).ToArray();
            var links=hashes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var complete=remove.Where(j=>j.Local||!links.Contains(j.Hash)||tasks.TryGetValue(j.Hash,out var t)&&t.progress>=1).ToArray();
            var qbHashes=complete.Where(j=>!j.Local).Select(j=>j.Hash).ToArray();
            if(qbHashes.Length>0)await client.RemoveLinks(qbHashes);
            foreach(var j in complete)state.Jobs.Remove(j.Key);
            state.Save();prefs.Save();nextView=DateTime.MinValue;
            jobs.Items.Clear();rendered=-1;Render();
            status.Text=$"已清空 {complete.Count(j=>true)} 项已完成下载"+(answer==DialogResult.No?"，文件已在回收站":"，视频文件保留")+(skipped>0?$"；{skipped} 项因目录非独占/文件不一致未删除":"");
        }catch(Exception ex)when(ex is IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException){status.Text="清空下载失败："+ex.Message;}
        finally{working=wasWorking;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
}
