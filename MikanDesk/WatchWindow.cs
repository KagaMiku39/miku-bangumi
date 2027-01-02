using System.Net;
using System.Net.WebSockets;

partial class Desk {
    static Size WatchFrame(Size area,int dpi){
        int width=area.Width*96/dpi-56,height=area.Height*96/dpi-136;
        int unit=Math.Clamp(Math.Min(width/16,height/9),27,58);
        return new Size(unit*16,unit*9);
    }
    string WatchWindow(Form parent,Uri service,WatchHello hello,string vlc,string source,string hash,string followName){
        bool host=hello.Role=="host";
        var frame=WatchFrame(Screen.FromControl(parent).WorkingArea.Size,parent.DeviceDpi);
        int width=frame.Width+32,bar=frame.Height+16;
        Action? restore=null;
        using var f=Dialog($"一起看   ·   第 {hello.Episode} 集   ·   分享者  {(host?hello.Name:followName)}",width,bar+48,()=>{
            if(restore==null)return false;
            restore();return true;
        });
        var video=Put(f,new Panel{BackColor=Color.Black,Enabled=false,Name="watchVideo"},16,6,frame.Width,frame.Height);
        var controls=Put(f,new Panel{BackColor=paper,Name="watchControls"},0,bar-6,width,52);
        var statusLine=Say(controls,"连接中…",12,6,76,36,true);
        statusLine.Visible=!host;
        var clock=Say(controls,"",width-323,6,121,36);
        var seek=Put(controls,new TrackBar{Maximum=10000,TickStyle=TickStyle.None,AutoSize=false,Enabled=false,AccessibleName="播放进度"},86,12,width-414,28);
        WatchPlayer? player=null;
        var pause=Command(controls,"暂停",12,6,68,()=>{
            if(player?.State is 3 or 4)player.Pause(player.State==3);
        });
        pause.Visible=host;pause.Enabled=false;
        SwitchBox? sharing=null;
        if(host){
            sharing=Put(controls,new SwitchBox{Text="共享中",Checked=true,AccessibleName="关闭共享并退出"},width-131,6,126,36);
            sharing.CheckedChanged+=(_,_)=>f.Close();
        }else Command(controls,"退出同看",width-119,6,106,f.Close);
        var screen=Command(controls,"全屏",width-202,6,64,()=>{});
        screen.AccessibleDescription="F11 或双击画面切换全屏，Esc 退出全屏";
        controls.BringToFront();
        long reveal=0;
        Point cursor=Point.Empty;
        void Toggle(){
            if(restore!=null){restore();return;}
            var saved=f.Bounds;
            var viewport=video.Bounds;
            var toolbar=controls.Bounds;
            var header=f.Controls.Cast<Control>().Where(c=>c!=video&&c!=controls&&c.Visible).ToArray();
            restore=()=>{
                restore=null;f.SuspendLayout();
                f.Bounds=saved;video.Bounds=viewport;controls.Bounds=toolbar;
                screen.Text="全屏";controls.Visible=true;
                foreach(var c in header)c.Visible=true;
                f.ResumeLayout();
            };
            f.SuspendLayout();
            foreach(var c in header)c.Hide();
            f.Bounds=Screen.FromControl(f).Bounds;
            video.Bounds=f.ClientRectangle;
            controls.Location=new Point((f.ClientSize.Width-controls.Width)/2,f.ClientSize.Height-controls.Height-f.LogicalToDeviceUnits(12));
            screen.Text="还原";controls.Show();controls.BringToFront();
            reveal=Environment.TickCount64;cursor=Cursor.Position;
            f.ResumeLayout();
        }
        screen.Click+=(_,_)=>Toggle();
        f.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.F11){e.SuppressKeyPress=true;Toggle();}
            if(restore!=null&&e.KeyCode==Keys.Tab){controls.Show();reveal=Environment.TickCount64;}
        };
        // The disabled native video surface delegates mouse input to its parent.
        f.MouseDoubleClick+=(_,e)=>{if(e.Button==MouseButtons.Left&&video.Bounds.Contains(e.Location))Toggle();};
        using var stop=new CancellationTokenSource();
        var token=stop.Token;
        string result=host?"已结束共享":"已退出同看";
        seek.Scroll+=(_,_)=>{if(host&&player is {Length:>0})player.Seek(player.Length*seek.Value/10000);};
        using var timer=new System.Windows.Forms.Timer{Interval=200};
        timer.Tick+=(_,_)=>{
            if(restore!=null){
                var point=Cursor.Position;
                if(point!=cursor||controls.Bounds.Contains(f.PointToClient(point))||seek.Capture)reveal=Environment.TickCount64;
                cursor=point;
                controls.Visible=Environment.TickCount64-reveal<2400;
            }
            if(player==null)return;
            if(player.State is 6 or 7){
                result=player.State==6?"播放结束":"播放失败，请检查媒体";
                f.Close();return;
            }
            long ms=Math.Max(0,player.Position),length=Math.Max(0,player.Length);
            static string Time(long value)=>$"{value/60000:00}:{value/1000%60:00}";
            clock.Text=Time(ms)+" / "+Time(length);
            pause.Text=player.State==4?"继续":"暂停";
            pause.Enabled=host&&player.State is 3 or 4;
            seek.Enabled=pause.Enabled&&length>0;
            if(!seek.Capture&&length>0)seek.Value=(int)Math.Clamp(ms*10000/length,0,10000);
        };
        var seen=new HashSet<IPEndPoint>();
        Task adding=Task.CompletedTask;
        async Task AddPeer(IPEndPoint endpoint){
            try{await client.AddWatchPeer(hash,endpoint,token);}catch(Exception){/* optional, never interrupt playback */}
        }
        void Discover(string[]? peers){
            if(hello.Port==0||peers==null||!adding.IsCompleted||seen.Count>=32||token.IsCancellationRequested)return;
            foreach(var value in peers.Take(9)){
                if(IPEndPoint.TryParse(value,out var endpoint)&&WatchEndpoint.Allowed(endpoint)&&seen.Add(endpoint)){
                    adding=AddPeer(endpoint);break;
                }
            }
        }
        async Task Run(){
            for(int attempt=0;;attempt++){
                try{
                    using var socket=await WatchWire.Connect(service,hello,token);
                    if(host){
                        _=Guid.ParseExact(await WatchWire.Read<string>(socket,token),"N");
                        token.ThrowIfCancellationRequested();
                        player??=new WatchPlayer(vlc,source,video.Handle);

                        while(true){
                            token.ThrowIfCancellationRequested();
                            await WatchWire.Send(socket,new WatchTick(Math.Max(0,player.Position),player.State==3),token);
                            var update=await WatchWire.Read<WatchReceipt>(socket,token);
                            token.ThrowIfCancellationRequested();
                            Discover(update.Peers);
                            sharing!.Text=$"共享 {update.Guests+1}/10";
                            await Task.Delay(180,token);
                        }
                    }
                    while(true){
                        var tick=await WatchWire.Read<WatchTick>(socket,token);
                        token.ThrowIfCancellationRequested();
                        if(tick.Position is <0 or >2592000000)throw new InvalidDataException();
                        player??=new WatchPlayer(vlc,source,video.Handle);
                        player.Follow(new(0,tick.Position,tick.Playing,true,false));
                        Discover(tick.Peers);
                        statusLine.Text=player.State is 3 or 4?(tick.Playing?"跟随中":"已暂停"):"缓冲中";
                    }
                }catch(Exception ex)when(!token.IsCancellationRequested&&attempt<2&&player!=null&&
                    ex is WebSocketException or IOException or OperationCanceledException){
                    if(!host)player.Pause(true);
                    if(host)sharing!.Text="重连中";else statusLine.Text="重连中";
                    await Task.Delay(800,token);
                }
            }
        }
        f.Shown+=async (_,_)=>{
            timer.Start();
            try{await Run();}
            catch(Exception ex){
                if(token.IsCancellationRequested)return;
                result=ex is NotSupportedException?ex.Message:player==null&&!host?
                    "请检查同版资源、人数和分享状态":"无法继续同看，请检查网络与 VLC";
                f.Close();
            }
        };
        f.FormClosing+=(_,_)=>{timer.Stop();stop.Cancel();};
        ScaleDialog(f);
        try{f.ShowDialog(parent);}
        finally{stop.Cancel();player?.Dispose();player=null;}
        return result;
    }
}
