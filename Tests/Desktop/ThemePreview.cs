using System.Diagnostics;
using System.Runtime.InteropServices;

partial class Desk {
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")]static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int left,int top,int width,int height,uint op);
    [DllImport("user32.dll")]static extern bool GetLayeredWindowAttributes(IntPtr window,out uint key,out byte alpha,out uint flags);
    internal void PreviewTheme(bool record,bool pages=false){
        Text="米库追番  ·  明暗切换验收（模拟数据，空格切换，Esc 退出）";
        for(int i=1;i<=54;i++){
            string hash=i.ToString("x40");
            var job=new Job($"101-{i}","星空观测日记",i,$"[模拟字幕组] 星空观测日记 第 {i:00} 集 [1080p]",hash,Host.Root);
            state.Jobs[job.Key]=job;
            tasks[hash]=new Transfer(hash,job.Title,i==54?"downloading":"stoppedUP",
                i==54?.56:1,i==54?3410000:0,"",Host.Root,i==54?100:0);
        }
        if(pages){SetTheme(true);Text="米库追番 · 三页切换验收（模拟数据）";}
        else Switch(false);
        Render();
        DesktopTests.Check(state.Jobs.Count==54&&tasks.Values.Count(t=>t.progress==1)==53,"54 simulated rows, one active");
        KeyPreview=true;
        KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Escape)Close();
            if(e.KeyCode==Keys.Space&&!search.Focused){e.SuppressKeyPress=true;SetTheme(!Night,true);}
        };
        // The regular close handler hides to tray. This test has no tray.
        VisibleChanged+=(_,_)=>{if(!Visible)Application.ExitThread();};
        using var tick=new System.Windows.Forms.Timer{Interval=800};
        tick.Tick+=(_,_)=>{
            var t=tasks[54.ToString("x40")];
            tasks[t.hash]=t with{progress=t.progress>.94?.56:t.progress+.002};
            Render();
        };
        tick.Start();
        if(record)TopMost=true;
        if(record)Shown+=async(_,_)=>{
            if(pages){
                ClientSize=LogicalToDeviceUnits(new Size(MinWidth,MinHeight));
                Location=new Point(Screen.FromControl(this).WorkingArea.Left+12,Top);
            }
            await Task.Delay(650);
            var area=RectangleToScreen(ClientRectangle);
            area.Y-=LogicalToDeviceUnits(28);
            area.Height+=LogicalToDeviceUnits(28);
            var hwnd=Handle;
            Console.WriteLine($"capture {area}, jobs {jobs.Bounds}, dpi {DeviceDpi}");
            using var finished=new CancellationTokenSource();
            var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var capture=Task.Run(()=>RecordTheme(hwnd,area,pages?20000:3900,pages,ready,finished.Token));
            if(pages){
                await Task.WhenAny(ready.Task,capture);
                try{await ExercisePageFrames();}
                finally{finished.Cancel();}
                await capture;
                Close();return;
            }
            for(int i=0;i<4;i++){
                await Task.Delay(500);
                var previous=fade;
                var sw=Stopwatch.StartNew();
                SetTheme(!Night,true);
                Console.WriteLine($"switch {i}: {sw.ElapsedMilliseconds}ms");
                DesktopTests.Check(previous==null||previous.IsDisposed,"previous transition released");
                // Form.Opacity uses SetLayeredWindowAttributes, unlike a precomposed snapshot.
                if(!Motion.Reduced()&&!SystemInformation.HighContrast)
                    DesktopTests.Check(fade is {Visible:true} current&&current.Owner==this&&
                        !GetLayeredWindowAttributes(current.Handle,out _,out _,out _),
                        "theme shows a precomposed layered snapshot");
            }
            await capture;
            Activate();
            DesktopTests.Check(search.Focus()&&search.Focused,"search focused before reversal");
            SetTheme(true,true);
            DesktopTests.Check(search.Focused,"first switch keeps search focused");
            await Task.Delay(65);
            PostMessageW(search.Handle,0x0102,(IntPtr)'星',1);
            SetTheme(false,true);
            await Task.Delay(400);
            DesktopTests.Check(search.Focused,"rapid reversal retains search focus");
            DesktopTests.Check(search.Text=="星","rapid reversal delivers queued input");
            DesktopTests.Check(!Night&&fade==null&&OrphanCount(this)==0&&jobs.Items.Count==54,
                "rapid reversal preserves theme, rows and visibility, releases overlay");
            SetTheme(true,true);
            var interrupted=fade;
            SelectPage(Page.Library);
            DesktopTests.Check(interrupted==null||interrupted.IsDisposed,"page change releases theme overlay");
            var pageOverlay=fade;
            SetTheme(false,true);
            DesktopTests.Check(pageOverlay==null||pageOverlay.IsDisposed,"theme change releases page overlay");
            await Task.Delay(400);
            DesktopTests.Check(fade==null&&shelf.Visible&&!jobs.Visible&&OrphanCount(this)==0,
                "interleaved transitions settle on library without stale controls");
            Close();
        };
        Application.Run(this);
    }
    static void RecordTheme(IntPtr hwnd,Rectangle area,int duration,bool pages,TaskCompletionSource ready,CancellationToken finished){
        var frames=new List<long>();
        using var frame=new Bitmap(area.Width/2,area.Height/2);
        var sw=Stopwatch.StartNew();
        var dc=GetDC(IntPtr.Zero);
        try{
            while(sw.ElapsedMilliseconds<duration&&!finished.IsCancellationRequested){
                var front=GetAncestor(WindowFromPoint(new Point(area.Left+30,area.Top+10)),2);
                if(front!=hwnd){
                    Console.WriteLine($"recording interrupted at {sw.ElapsedMilliseconds}ms expected={hwnd} actual={front}");
                    break;
                }
                using(var g=Graphics.FromImage(frame)){
                    var target=g.GetHdc();
                    try{
                        if(!StretchBlt(target,0,0,frame.Width,frame.Height,dc,area.X,area.Y,area.Width,area.Height,0x40CC0020))
                            throw new InvalidOperationException("Screen capture failed");
                    }finally{g.ReleaseHdc(target);}
                }
                long stamp=sw.ElapsedMilliseconds;
                frame.Save($"frame-{stamp:0000}.bmp",System.Drawing.Imaging.ImageFormat.Bmp);
                frames.Add(stamp);
                ready.TrySetResult();
                Thread.Sleep(8);
            }
            if(pages)DesktopTests.Check(finished.IsCancellationRequested,"capture reached settled final page");
            Console.WriteLine($"recorded {frames.Count} frames");
            if(pages)CheckDarkPageFrames(frames);
        }finally{ReleaseDC(IntPtr.Zero,dc);}
    }
}
