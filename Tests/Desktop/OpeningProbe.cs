using System.Diagnostics;
using System.Runtime.InteropServices;

partial class Desk {
    [DllImport("user32.dll",EntryPoint="GetWindowRect")]
    static extern bool OpeningRect(IntPtr hwnd,out Rectangle rect);
    internal void CheckOpening(string mode,Stopwatch watch){
        SetTheme(true);
        TopMost=true;
        long hwnd=0;
        HandleCreated+=(_,_)=>Interlocked.Exchange(ref hwnd,Handle.ToInt64());
        HandleDestroyed+=(_,_)=>Interlocked.Exchange(ref hwnd,0);
        if(IsHandleCreated)hwnd=Handle.ToInt64();
        if(mode=="background"){
            Show();Application.DoEvents();
            DesktopTests.Check(!Visible,"silent startup remains hidden");
            watch.Restart();
        }
        void Sample(string name,Action open){
            using var started=new ManualResetEventSlim();
            using var done=new CancellationTokenSource();
            var capture=Task.Run(()=>{
                using var frame=new Bitmap(240,144);
                var dc=GetDC(IntPtr.Zero);
                var frames=new List<(long ms,int white,int patches)>();
                var bright=new bool[42,76];
                try{
                    started.Set();
                    while(!done.IsCancellationRequested){
                        Thread.Sleep(6);
                        var h=(IntPtr)Interlocked.Read(ref hwnd);
                        if(h==0||!IsWindowVisible(h)||!OpeningRect(h,out var r))continue;
                        // GetWindowRect returns right and bottom in the last two fields.
                        int w=r.Width-r.X,height=r.Height-r.Y;
                        if(w<500||height<350||GetAncestor(WindowFromPoint(new Point(r.X+80,r.Y+32)),2)!=h)continue;
                        using(var g=Graphics.FromImage(frame)){
                            var target=g.GetHdc();
                            try{
                                if(!StretchBlt(target,0,0,240,144,dc,r.X,r.Y,w,height,0x40CC0020))continue;
                            }finally{g.ReleaseHdc(target);}
                        }
                        int white=0;
                        // Skip caption and borders. A small tooltip can remain above the client.
                        for(int y=13;y<139;y+=3)for(int x=6;x<234;x+=3){
                            var c=frame.GetPixel(x,y);
                            bool lit=c.R>226&&c.G>226&&c.B>226;
                            bright[(y-13)/3,(x-6)/3]=lit;
                            if(lit)white++;
                        }
                        // Detect a solid patch in the sidebar, search box or controls
                        // even when the rest of the client stays dark.
                        int patches=0;
                        for(int i=1;i<41;i++)for(int j=1;j<75;j++){
                            if(!bright[i,j]||!bright[i-1,j-1]||!bright[i+1,j+1]||
                               !bright[i+1,j-1]||!bright[i-1,j+1])continue;
                            var p=new Point(r.X+(6+j*3)*w/240,r.Y+(13+i*3)*height/144);
                            if(GetAncestor(WindowFromPoint(p),2)==h){patches++;break;}
                        }
                        frames.Add((watch.ElapsedMilliseconds,white,patches));
                    }
                }finally{ReleaseDC(IntPtr.Zero,dc);}
                return frames;
            });
            started.Wait();
            long input=-1,start=watch.ElapsedMilliseconds;
            try{
                open();
                BeginInvoke((Action)(()=>input=watch.ElapsedMilliseconds));
                long until=watch.ElapsedMilliseconds+1300;
                while(watch.ElapsedMilliseconds<until){Application.DoEvents();Thread.Sleep(5);}
            }finally{done.Cancel();}
            var frames=capture.GetAwaiter().GetResult();
            DesktopTests.Check(Visible&&ShowInTaskbar&&WindowState==FormWindowState.Normal&&
                Bounds.IntersectsWith(Screen.FromControl(this).WorkingArea)&&input>=start&&frames.Count>=3,
                "visible and responding "+name);
            int peak=frames.Max(f=>f.white),stable=frames[^1].white;
            int patchFrames=frames.Count(f=>f.patches>0);
            Console.WriteLine($"OPEN {name} show={start} firstSample={frames[0].ms} queued={input} frames={frames.Count} peak={peak} stable={stable} patchFrames={patchFrames}");
            // 3192 samples. Detect broad bright frames even if a small tooltip remains.
            DesktopTests.Check(peak<320&&peak-stable<200&&patchFrames==0,"no white patch on opening "+name);
        }
        try{
            if(mode=="first")Sample(mode,Show);else Sample(mode,Display);
            Hide();Application.DoEvents();watch.Restart();
            Sample("reopen",Display);
        }finally{Hide();tray.Dispose();}
    }
}
