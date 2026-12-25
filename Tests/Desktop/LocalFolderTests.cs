static partial class DesktopTests {
    internal static void CheckRecovery(){
        var q=new QueueRecovery();
        Transfer Row(int i)=>new(i.ToString("x40"),"test",i>12?"queuedDL":i%2==0?"metaDL":"stalledDL",0,0,"","",1<<20,priority:i,trackers_count:i>22?45:0);
        var rows=Enumerable.Range(1,24).Select(Row).ToArray();
        string? Sample(int seconds,bool owned=true){
            rows[6]=rows[6] with{dlspeed=2048,downloaded=seconds*2048,state="downloading"};
            return q.Observe(rows,12,seconds*1000L,t=>owned||t.priority!=4);
        }
        Check(!Enumerable.Range(0,40).Any(i=>Sample(i*3)!=null),"slow queue held for two minutes");
        Check(Sample(120)==rows[22].hash&&Sample(123)==null,"starved 12 slots promote one tracked episode, not a burst");
        Check(!Enumerable.Range(0,60).Any(i=>Sample(150+i*3,false)!=null),"external active task prevents rescue");
        rows[0]=rows[0] with{dlspeed=300000};
        Check(!Enumerable.Range(0,60).Any(i=>Sample(330+i*3)!=null),"healthy peer prevents unnecessary reordering");
        var magnet=new DirectRelease("AnimeGarden","test",rows[0].hash,"","magnet:?xt=urn:btih:"+rows[0].hash+"&tr=http://localhost/",1,210,0);
        string clean=Desk.CatalogMagnet(magnet);
        Check(clean.Split("&tr=").Length==4&&!clean.Contains("localhost")&&Desk.CatalogMagnet(magnet with{Source="custom"})==magnet.Magnet,"public index gets fixed trackers only");
    }
}
partial class Desk {
    internal void ExerciseLocalFolders(){
        if(!Host.Root.StartsWith(Path.GetFullPath(".")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException();
        Show();Switch(true);state.Jobs.Clear();state.Blocked.Clear();
        string top=Directory.CreateDirectory(Path.Combine(Host.Root,"其他下载器")).FullName;
        foreach(string relative in new[]{@"第一季\01.mkv",@"第一季\01 另版.mp4",@"第二季\01.mkv",@"第二季\特典\01.mkv",@"第二季\临时.mkv.!qB",@"第二季\空.mkv",@".隐藏\01.mkv"}){
            string file=Path.Combine(top,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file,relative.EndsWith("空.mkv")?[]:[1,2,3]);
        }
        void Rescan(){
            var job=ScanLocalAnime();
            while(!job.IsCompleted){Application.DoEvents();Thread.Sleep(5);}
            job.GetAwaiter().GetResult();
        }
        Rescan();var local=state.Jobs.Values.Where(j=>j.Folder==top).ToArray();
        DesktopTests.Check(local.Length==4&&local.Select(j=>IdOf(j.Key)).Distinct().Count()==1&&local.All(j=>j.Local&&IsFolderCard(IdOf(j.Key))),"external folder gets its own card, excludes hidden, incomplete and empty files");
        var id=IdOf(local[0].Key);Rescan();
        DesktopTests.Check(local.All(j=>state.Jobs.GetValueOrDefault(j.Key)==j)&&state.Jobs.Values.Count(j=>j.Folder==top)==4,"re-scan preserves identical episode numbers across seasons");
        var poster=shelf.Controls.OfType<Poster>().Single(p=>p.Id==id);
        DesktopTests.Check(poster.ContextMenuStrip!.Items.Count==2,"local card shows directory actions only");
        string played="";PreviewPlayback=file=>played=file;
        BeginInvoke((Action)(()=>{
            var modal=OwnedForms.Single(f=>f.Text=="本地视频");
            var list=modal.Controls.OfType<ListBox>().Single();
            void Choose(string label){
                list.SelectedIndex=list.Items.Cast<LocalItem>().Select((item,i)=>(item,i)).Single(x=>x.item.Label==label).i;
                var r=list.GetItemRectangle(list.SelectedIndex);
                typeof(Control).GetMethod("OnMouseClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
                    .Invoke(list,[new MouseEventArgs(MouseButtons.Left,1,5,r.Top+5,0)]);
            }
            Choose("第二季");Choose("特典");Choose("01.mkv");
            DesktopTests.Check(modal.Visible&&played==Path.Combine(top,@"第二季\特典\01.mkv"),"folder navigation plays the exact nested file and stays open");
            modal.Controls.OfType<SoftButton>().Single(b=>b.Text=="上一级").PerformClick();
            DesktopTests.Check(list.Items.Count==2&&list.SelectedItem?.ToString()=="特典","back restores the previous directory selection");
            modal.Close();
        }));
        poster.ContextMenuStrip.Items[0].PerformClick();
        using var image=new Bitmap(192,92);
        using(var g=Graphics.FromImage(image))g.Clear(Color.Orange);
        poster.Cover=image;poster.Picked=true;
        byte[] Snapshot(){
            using var frame=new Bitmap(poster.Width,poster.Height);
            poster.DrawToBitmap(frame,poster.ClientRectangle);
            using var buffer=new MemoryStream();frame.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
            return System.Security.Cryptography.SHA256.HashData(buffer.ToArray());
        }
        var first=Snapshot();
        for(int i=0;i<20;i++){poster.Picked=!poster.Picked;Snapshot();}
        DesktopTests.Check(first.SequenceEqual(Snapshot()),"20 selection toggles reproduce exact title, subtitle and border pixels");
        poster.Cover=null;
        // The artwork fills the slot and overflows it, so the caller's clip
        // crops it to the same rectangle on every card. Fitting inside the
        // slot instead gave each card its own art size and neighbours did not
        // line up.
        DesktopTests.Check(Poster.ArtBounds(new(0,0,200,300),new(400,200))==new Rectangle(-200,0,600,300)
            &&Poster.ArtBounds(new(0,0,200,300),new(100,300))==new Rectangle(0,-150,200,600),
            "artwork fills and overflows the slot for both landscape and narrow cover");
        Hide();
    }
}
