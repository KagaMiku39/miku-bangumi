using System.Net;
using System.Net.Http;
using System.Net.Http.Json;

// Separate session, no persistence, no import into the embedded queue.
sealed class IndependentQueue:IDisposable {
    readonly HttpClient http;
    public IndependentQueue(int port){
        if(port is <1 or >65535||port==Host.Port)throw new ArgumentException("请填写独立 qB 的 Web UI 端口。");
        http=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=true}){
            BaseAddress=new($"http://127.0.0.1:{port}/api/v2/"),Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=16<<20};
        http.DefaultRequestHeaders.Referrer=http.BaseAddress;
    }
    public async Task Connect(string username,string password){
        if(password.Length>0){
            var html=await http.GetStringAsync("/");
            if(!html.Contains("qBittorrent",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请检查 qB 的 Web UI 端口。");
            using var form=new FormUrlEncodedContent(new Dictionary<string,string>{{"username",username},{"password",password}});
            using var response=await http.PostAsync("auth/login",form);
            // 5.x can send an empty success body. Verify the authenticated version below.
            if(!response.IsSuccessStatusCode||string.Equals((await response.Content.ReadAsStringAsync()).Trim(),"Fails.",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("连接失败，请核对账号和密码。");
        }
        var version=await http.GetStringAsync("app/version");
        if(!version.TrimStart('v').StartsWith("5.",StringComparison.Ordinal))throw new InvalidDataException("请连接本机 qBittorrent 5.x。");
    }
    public async Task<Transfer[]> List()=>await http.GetFromJsonAsync<Transfer[]>("torrents/info")??[];
    public async Task<int> Apply(Transfer[] selected,bool stop){
        if(selected.Length==0)return 0;
        var live=(await List()).ToDictionary(t=>t.hash);
        var hashes=selected.Where(t=>live.TryGetValue(t.hash,out var row)&&
            row.save_path.Equals(t.save_path,StringComparison.OrdinalIgnoreCase)&&CanChange(row,stop)).Select(t=>t.hash).Distinct().ToArray();
        if(hashes.Length==0)return 0;
        using var form=new FormUrlEncodedContent(new Dictionary<string,string>{{"hashes",Downloader.Hashes(hashes)}});
        using var result=await http.PostAsync("torrents/"+(stop?"stop":"start"),form);
        result.EnsureSuccessStatusCode();
        return hashes.Length;
    }
    internal static bool CanChange(Transfer t,bool stop)=>t.progress<1&&(stop?
        t.state is "downloading" or "queuedDL" or "stalledDL" or "metaDL" or "forcedDL" or "forcedMetaDL":
        t.state is "stoppedDL" or "pausedDL");
    public void Dispose()=>http.Dispose();
}

partial class Desk {
    void ShowIndependentQueue(){
        using var f=Dialog("独立 qBittorrent",660,444);
        var note=Say(f,"独立 qB 5.x → 选项 → Web UI，启用后填写本机端口和登录信息。",22,7,614,30);
        TextBox Field(string hint,int x,int width,string initial="")=>Put(f,new TextBox{AccessibleName=hint,PlaceholderText=hint,Text=initial,BorderStyle=BorderStyle.FixedSingle},x,50,width,30);
        var port=Field("端口",22,88,"8080");
        var user=Field("用户名",120,134,"admin");
        var password=Field("密码 · 仅本次",264,247);password.UseSystemPasswordChar=true;
        var list=Put(f,new ListView{AccessibleName="独立 qB 任务",View=View.Details,MultiSelect=true,FullRowSelect=true,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.None,ShowItemToolTips=true},22,95,616,242);
        list.Columns.Add("独立任务",344);list.Columns.Add("进度",77);list.Columns.Add("状态",158);
        var info=Say(f,"仅操作选中项，米库的全局暂停不影响这里。",22,342,615,30);
        IndependentQueue? remote=null;
        bool pending=false;
        using var clock=new System.Windows.Forms.Timer{Interval=2000};
        SoftButton link=null!,resume=null!,stop=null!;
        link=Command(f,"连接",521,45,117,()=>_=Poll(null,true),true);
        resume=Command(f,"开始",22,384,100,()=>_=Poll(false));
        stop=Command(f,"暂停",132,384,100,()=>_=Poll(true));
        Command(f,"关闭",530,384,108,f.Close);
        Transfer[] Selection()=>list.SelectedItems.Cast<ListViewItem>().Select(r=>(Transfer)r.Tag!).ToArray();
        void ControlsState(){
            var current=Selection();
            link.Enabled=!pending;
            stop.Enabled=!pending&&remote!=null&&current.Any(t=>IndependentQueue.CanChange(t,true));
            resume.Enabled=!pending&&remote!=null&&current.Any(t=>IndependentQueue.CanChange(t,false));
            port.Enabled=user.Enabled=password.Enabled=remote==null&&!pending;
        }
        async Task Poll(bool? action,bool connect=false){
            if(pending||f.IsDisposed||(!connect&&remote==null))return;
            pending=true;if(connect||action.HasValue)ControlsState();
            try{
                if(connect){
                    if(remote!=null){clock.Stop();remote.Dispose();remote=null;list.Items.Clear();link.Text="连接";info.Text="已断开";return;}
                    if(!int.TryParse(port.Text,out int n))throw new ArgumentException("请填写端口。");
                    remote=new IndependentQueue(n);
                    await remote.Connect(user.Text,password.Text);if(f.IsDisposed)return;
                    password.Clear();link.Text="断开";clock.Start();
                    info.Text="已连接本机端口 "+n+" · 只控制选中项";
                }
                if(action.HasValue){
                    int count=await remote!.Apply(Selection(),action.Value);
                    if(f.IsDisposed)return;
                    info.Text=count==0?"任务已变化，请重新选择":$"已请求{(action.Value?"暂停":"开始")} {count} 项 · 以列表状态为准";
                }
                var rows=(await remote!.List()).OrderBy(t=>t.hash).ToArray();
                if(f.IsDisposed)return;
                var keys=Selection().Select(t=>t.hash).ToHashSet();
                bool rebuild=!list.Items.Cast<ListViewItem>().Select(r=>r.Name).SequenceEqual(rows.Select(t=>t.hash));
                if(rebuild)list.BeginUpdate();
                try{
                    if(rebuild)list.Items.Clear();
                    for(int i=0;i<rows.Length;i++){
                        var t=rows[i];
                        var row=rebuild?new ListViewItem(new[]{t.name,"",""}){Name=t.hash}:list.Items[i];
                        row.Tag=t;row.ToolTipText=t.save_path;
                        string msg=t.progress>=1?"已完成":Stopped(t)?"已暂停":t.state switch{
                            "queuedDL"=>"排队中","stalledDL"=>"等待节点","metaDL" or "forcedMetaDL"=>"读取种子",
                            "downloading" or "forcedDL"=>$"{t.dlspeed/1048576d:0.00} MiB/s",_=>t.state};
                        string progress=t.progress.ToString("P1");
                        if(row.Text!=t.name)row.Text=t.name;
                        if(row.SubItems[1].Text!=progress)row.SubItems[1].Text=progress;
                        if(row.SubItems[2].Text!=msg)row.SubItems[2].Text=msg;
                        if(rebuild){list.Items.Add(row);row.Selected=keys.Contains(t.hash);}
                    }
                }finally{if(rebuild)list.EndUpdate();}
            }catch(Exception ex){
                if(f.IsDisposed)return;
                clock.Stop();remote?.Dispose();remote=null;
                if(!f.IsDisposed){
                    link.Text="连接";password.Clear();list.Items.Clear();
                    info.Text=ex is ArgumentException or InvalidDataException?ex.Message:"未连接，请核对本机 Web UI 端口、账号和密码。";
                }
            }finally{pending=false;if(!f.IsDisposed)ControlsState();}
        }
        clock.Tick+=(_,_)=>_=Poll(null);
        list.SelectedIndexChanged+=(_,_)=>{if(!pending)ControlsState();};
        f.FormClosed+=(_,_)=>{clock.Stop();remote?.Dispose();};
        ControlsState();ScaleDialog(f);f.ShowDialog(this);
    }
}
