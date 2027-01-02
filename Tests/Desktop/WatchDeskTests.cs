using System.Net.WebSockets;
using System.Net.Http;
using static DesktopTests;

partial class Desk {
    internal static void ExerciseWatch(){
        foreach(var (area,dpi) in new[]{(new Size(1920,1040),168),(new Size(1366,728),120),(new Size(1280,680),144)}){
            var frame=WatchFrame(area,dpi);
            Check(frame.Width*9==frame.Height*16&&(frame.Width+32)*dpi<=area.Width*96&&(frame.Height+112)*dpi<=area.Height*96,"16:9 within work area "+dpi);
        }
        var uri=new Uri("ws://127.0.0.1:49832/v1/watch");
        string folder=Directory.CreateDirectory(Path.Combine(Host.Root,"同看测试")).FullName;
        var qb=new StreamingDeskQb{Hash=new string('e',40),Folder=folder,State="uploading",Progress=1};
        using(var file=File.Create(Path.Combine(folder,qb.Name))){
            file.Write("YUV4MPEG2 W160 H90 F25:1 Ip A1:1 C420jpeg\n"u8);
            byte[] frame=new byte[160*90*3/2];
            for(int i=0;i<750;i++){
                file.Write("FRAME\n"u8);
                Array.Fill(frame,(byte)(i%200+20));
                file.Write(frame);
            }
            qb.FileSize=file.Length;
            qb.Pieces=(int)((file.Length+qb.PieceSize-1)/qb.PieceSize);
        }
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();desk.clock.Stop();
        desk.state.Jobs.Clear();desk.state.ExternalJobs.Clear();desk.state.DownloadsPaused=false;
        var job=new Job("960300000-1","星空旅行",1,"测试发布",qb.Hash,folder);
        desk.state.Jobs[job.Key]=job;
        desk.tasks=new(){[qb.Hash]=qb.Row()};
        var ep=desk.Episodes().Single(e=>e.Key==job.Key);
        string series=WatchWire.Series(ep.Id),resource=WatchResource.Id(new(qb.Hash,qb.Name,0,qb.FileSize,qb.PieceSize,qb.Pieces));
        void Capture(Form f,string name){
            using var image=new Bitmap(f.Width,f.Height);
            f.DrawToBitmap(image,f.ClientRectangle);
            image.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
        using var limit=new CancellationTokenSource(30000);
        var token=limit.Token;
        using var remote=Task.Run(()=>WatchWire.Connect(uri,new("host",series,resource,1,Name:"月光旅行者"),token)).GetAwaiter().GetResult();
        var room=Guid.Parse(Task.Run(()=>WatchWire.Read<string>(remote,token)).GetAwaiter().GetResult());
        async Task Extra(int number){
            using var channel=await WatchWire.Connect(uri,new("host",series,resource,number,Name:"同看伙伴 "+number),token);
            await WatchWire.Read<string>(channel,token);
            while(true){
                await WatchWire.Send(channel,new WatchTick(0,false),token);
                await WatchWire.Read<WatchReceipt>(channel,token);
                await Task.Delay(400,token);
            }
        }
        var others=Enumerable.Range(2,7).Select(n=>Task.Run(()=>Extra(n))).ToArray();
        var send=Task.Run(async()=>{
            while(!token.IsCancellationRequested){
                await WatchWire.Send(remote,new WatchTick(8000,false),token);
                await WatchWire.Read<WatchReceipt>(remote,token);
                await Task.Delay(200,token);
            }
        });
        static Control Bar(Form player)=>player.Controls["watchControls"]!;
        static void Raise(Form player,string action,EventArgs e)=>
            typeof(Control).GetMethod(action,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.Invoke(player,[e]);
        void ExerciseScreen(Form player){
            var screen=Bar(player).Controls.OfType<SoftButton>().Single(b=>b.Text=="全屏");
            var window=player.Bounds;
            screen.PerformClick();
            Check(player.Bounds==Screen.FromControl(player).Bounds&&player.Controls["watchVideo"]!.Bounds==player.ClientRectangle,
                "fullscreen covers current monitor");
            Capture(player,"watch-full");
            Raise(player,"OnKeyDown",new KeyEventArgs(Keys.Escape));
            Check(player.Visible&&player.Bounds==window&&screen.Text=="全屏","Escape restores window without leaving");
            Raise(player,"OnKeyDown",new KeyEventArgs(Keys.F11));
            Check(screen.Text=="还原","F11 fullscreen");
            Raise(player,"OnMouseDoubleClick",new MouseEventArgs(MouseButtons.Left,2,120,120,0));
            Check(player.Bounds==window,"double click restores");
        }
        using var timer=new System.Windows.Forms.Timer{Interval=250};
        int step=0,ticks=0;
        timer.Tick+=(_,_)=>{
            if(token.IsCancellationRequested)throw new TimeoutException($"stage {step}");
            var f=desk.OwnedForms.SingleOrDefault(d=>d.Text=="选集播放");
            if(f==null)return;
            var share=f.Controls.OfType<SwitchBox>().Single(x=>x.Text.StartsWith("共享"));
            var row=f.Controls.OfType<ShelfPanel>().SelectMany(p=>p.Controls.OfType<SoftButton>()).FirstOrDefault(x=>x.Text=="月光旅行者");
            var player=f.OwnedForms.FirstOrDefault(x=>x.Text.StartsWith("一起看"));
            if(step==0&&row!=null){
                var list=(ShelfPanel)row.Parent!;
                if(list.Controls.Count!=8)return;
                list.ScrollControlIntoView(list.Controls[^1]);
                Check(list.VerticalScroll.Visible&&!list.HorizontalScroll.Visible&&list.AutoScrollPosition.Y<0,"eight shares scroll vertically");
                list.ScrollControlIntoView(row);
                Check(!share.Checked&&row.Enabled&&row.Text=="月光旅行者","same show listed with sharing off");
                list.AutoScrollPosition=Point.Empty;
                Capture(f,"watch-list");
                list.ScrollControlIntoView(row);
                step=1;row.PerformClick();return;
            }
            if(step==1&&f.OwnedForms.FirstOrDefault(x=>x.Text=="同看昵称") is {} naming){
                var field=naming.Controls.OfType<CollectionField>().Single();
                var save=naming.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存");
                Capture(naming,"watch-name");
                field.Edit.Text="   ";save.PerformClick();
                Check(!save.Enabled&&desk.prefs.WatchName=="","name required without mutation");
                field.Edit.Text="  星空  ";save.PerformClick();
                Check(LibraryPrefs.Read().WatchName=="星空","nickname trimmed and persisted");
                return;
            }
            if(step==1&&player!=null&&Bar(player).Controls.OfType<Label>().Any(l=>l.Text.StartsWith("00:08"))){
                Check(!Bar(player).Controls.OfType<TrackBar>().Single().Enabled&&!Bar(player).Controls.OfType<SoftButton>().Any(b=>b.Visible&&b.Text=="继续"),"one click opens paused guest at eight seconds without controls");
                var video=player.Controls["watchVideo"]!;
                Check(Math.Abs(video.Width*9-video.Height*16)<20&&!player.AutoScroll,"actual video viewport 16:9 without form scrollbars");
                Capture(player,"watch-guest");ExerciseScreen(player);
                step=2;player.Close();return;
            }
            if(step==2&&share.Enabled){
                step=3;share.Checked=true;return;
            }
            if(step==3&&player!=null&&Bar(player).Controls.OfType<TrackBar>().Single().Enabled){
                if(++ticks<6)return;
                var pause=Bar(player).Controls.OfType<SoftButton>().Single(b=>b.Text=="暂停");
                Check(pause.Enabled&&player.Text.Contains("星空"),"only host has controls and nickname is reused");
                step=4;pause.PerformClick();return;
            }
            if(step==4&&player!=null&&Bar(player).Controls.OfType<SoftButton>().Any(b=>b.Text=="继续")){
                Capture(player,"watch-host");ExerciseScreen(player);
                step=5;Bar(player).Controls.OfType<SwitchBox>().Single().Checked=false;return;
            }
            if(step==5&&share.Enabled){
                Check(!share.Checked&&player==null&&qb.Adds+qb.Starts+qb.Stops==0,"share off closes playback without task changes");
                timer.Stop();f.Close();
            }
        };
        timer.Start();
        try{desk.Playback([ep],testService:uri);}
        finally{limit.Cancel();desk.Hide();}
        Check(step==5,"both windows exercised");
        try{Task.WhenAll(others.Append(send)).GetAwaiter().GetResult();}catch(OperationCanceledException){}
    }
}
