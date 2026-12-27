using System.Runtime.InteropServices;
partial class Desk {
    internal void CheckRepeatDrag(){
        ShowInTaskbar=false;
        Opacity=0;
        Show();Switch(false);
        for(int i=1;i<=54;i++){
            string hash=i.ToString("x40");
            var job=new Job($"101-{i}","测试",i,"测试",hash,Host.Root);
            state.Jobs[job.Key]=job;
            tasks[hash]=new Transfer(hash,job.Title,"stoppedUP",1,0,"",Host.Root,0);
        }
        Render();
        ShowBall(true);
        try{
            var fw=ball!;
            int missed=0;
            var poll=new PlanPoll{Reply=new()};
            using var http=new HttpClient(poll){BaseAddress=new Uri("http://fake.invalid/")};
            var downloader=new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask);
            var pending=downloader.List();
            foreach(int rate in new[]{3410000,10,0,-1}){
                var hash=54.ToString("x40");
                tasks[hash]=tasks[hash] with{state=rate<0?"stoppedUP":rate==0?"stalledDL":"downloading",
                    dlspeed=Math.Max(0,rate),progress=rate<0?1:.04};
                Render();Application.DoEvents();
                Console.WriteLine(fw.AccessibleName);
                DesktopTests.Check(fw.AccessibleName!.Contains(rate switch{
                    10=>"0.01 KiB/s",0=>"0 KiB/s",-1=>"54/54",_=>"3.25 MiB/s"})&&
                    fw.AccessibleName.Contains(rate<0?"100%":"98.2%"),"progress and rate agree with simulated snapshot");
                for(int i=0;i<4;i++){
                    if(i==2){
                        ShowBall(false);
                        if(rate==0)fw.InjectStaleHit();
                        ShowBall(true);Application.DoEvents();
                    }
                    if(!fw.CheckDrop(i%2==0,i==1&&rate==10))missed++;
                    jobs.TopItem=jobs.Items[i];Application.DoEvents();
                }
                fw.CheckToggle();
                var start=Location;
                Left+=4;Application.DoEvents();
                DesktopTests.Check(Left==start.X+4&&jobs.TopItem?.Index==3,"main window moves and scrolls during a delayed response");
                Location=start;
                Switch(true);Switch(false);Application.DoEvents();
                DesktopTests.Check(jobs.Visible&&!shelf.Visible&&!pending.IsCompleted,"navigation stays responsive");
            }
            poll.Reply.SetResult(tasks[54.ToString("x40")]);
            var until=Environment.TickCount64+2500;
            while(!pending.IsCompleted&&Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(5);}
            DesktopTests.Check(pending.IsCompletedSuccessfully&&pending.Result.Single().progress==1,"delayed download response returns");
            DesktopTests.Check(missed==0,$"repeat drag, missed={missed}");
        }finally{ShowBall(false);ball?.Dispose();Hide();}
    }
}
sealed partial class FloatWindow {
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr window,IntPtr region,bool redraw);
    internal void InjectStaleHit(){
        DesktopTests.Check(SetWindowRgn(Handle,CreateRectRgn(0,Height-CardPx,Width,Height),true)!=0,"inject stale native hit area");
    }
    internal void CheckToggle(){
        bool before=expanded;
        var p=new Point(LogicalToDeviceUnits(270),ContentTop+LogicalToDeviceUnits(65));
        DesktopTests.Check(WindowFromPoint(PointToScreen(p))==Handle,"detail button reachable");
        OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
        OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
        var until=Environment.TickCount64+1500;
        while(morphing&&Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(8);}
        DesktopTests.Check(!morphing&&before!=expanded,"detail click changes state");
    }
    internal bool CheckDrop(bool low,bool stale){
        var area=Screen.PrimaryScreen!.WorkingArea;
        var start=new Point(RealBounds.Left+Width/2,RealBounds.Top+ContentTop+CardPx/2);
        var dest=new Point(area.Left+area.Width/4+(low?40:0),low?area.Bottom-CardPx-50:area.Top+50);
        var local=PointToClient(start);
        if(WindowFromPoint(start)!=Handle)return false;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,local.X,local.Y,0));
        // Use a synthetic pointer offset without moving the user's mouse.
        var p=MousePosition;
        origin=new Point(p.X-100,p.Y);
        anchor=new Point(p.X-dest.X,p.Y-WindowTop(dest).Y);
        OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,local.X,local.Y,0));
        // Inject the observed routing failure: only the old lower strip accepts clicks.
        if(stale)InjectStaleHit();
        OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,local.X,local.Y,0));
        Application.DoEvents();
        var center=new Point(card.X+Width/2,card.Y+CardPx/2);
        var got=WindowFromPoint(center);
        var external=Task.Run(()=>WindowFromPoint(center)).Result;
        var blank=Task.Run(()=>WindowFromPoint(new Point(center.X,RealBounds.Top+(low?50:Height-50)))).Result;
        Console.WriteLine($"drop={dest} actual={RealBounds.Location} cached={Location} local={PointToClient(center)} hit={got==Handle} external={external==Handle} blank={blank==Handle} enabled={IsWindowEnabled(Handle)}");
        return external==Handle&&blank!=Handle&&got==Handle&&alignBottom==low&&RealBounds.Location==WindowTop(card)&&!Capture;
    }
}
