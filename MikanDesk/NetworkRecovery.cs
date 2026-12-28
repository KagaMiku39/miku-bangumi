using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

readonly record struct LinkState(bool? Internet,uint Cost,bool Wifi){
    public string Label=>Internet switch{
        false=>"Windows 未确认联网",
        null=>"网络未知",
        _ when (Cost&0xF0006)!=0=>"计量网络",
        _ when Cost==1=>Wifi?"非计量 · Wi-Fi 已连接":"非计量网络",
        _=>"费用未知"
    };
    [ComImport,Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICost { void GetCost(out uint cost,IntPtr destination); }
    internal static LinkState Read(){
        // Only aggregate Windows signals. Never query network names, addresses or a probe URL.
        bool? online=null;
        uint cost=0;
        bool wifi=false;
        try{
            var type=Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))!;
            object manager=Activator.CreateInstance(type)!;
            online=((dynamic)manager).IsConnectedToInternet;
            ((ICost)manager).GetCost(out cost,IntPtr.Zero);
            wifi=NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211&&n.OperationalStatus==OperationalStatus.Up);
        }catch{ /* Missing cost information must never imply an unmetered link. */ }
        return new(online,cost,wifi);
    }
}

sealed class LinkWatch {
    internal LinkState State {get;private set;}
    long resume;
    internal bool Ready(long now)=>State.Internet==true&&now>=resume;
    internal bool Update(LinkState next,long now,bool changed=false){
        if(!changed&&next==State)return false;
        State=next;
        resume=now+6000;
        return true;
    }
}

partial class Desk {
    async Task<bool> NetworkDetails(Form owner,bool held){
        try{
            string summary="内置下载器未运行，配置未知";
            if(!testing&&Downloader.Running()){
                try{summary=await client.RouteSummary();}
                catch{summary="无法读取下载器配置";}
            }
            if(owner.IsDisposed||quit)return held;
            string question=held?"解除严格暂停？已暂停任务仍需手动继续。":
                "启用严格暂停？将暂停本应用管理的内置下载，阻止添加、启动和登录恢复。";
            string text=$"{link.State.Label}（热点可能未标为计量）\n"+
                "元数据和检索按来源使用系统代理或直连。内置控制仅走本机。\n"+
                summary+"\n开关仅在代理生效时适用。Tracker、DHT、Peer 和 Web Seed 的实际出口未知。\n"+
                "VPN、TUN 和外部下载器需单独检查。直连可能向节点暴露出口 IP。\n\n"+
                "限速可在主窗口选择。严格暂停不控制外部下载器或其他程序。\n"+question;
            return MessageBox.Show(owner,text+"（保存后生效）","网络与代理",MessageBoxButtons.YesNo,MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2)==DialogResult.Yes?!held:held;
        }catch{return held;}
    }
    bool pausePending,checkingPause,proxyConflict;
    long pauseRetry;
    async Task EnforcePause(){
        if(checkingPause||working||busy||directWorking||directPlanning||switchRunning||updating||
            Environment.TickCount64<pauseRetry)return;
        checkingPause=true;
        try{
            if(!Downloader.Running()){
                if(pausePending)status.Text="严格暂停 · 内置下载器未运行";
                pausePending=false;return;
            }
            // qB can load resume data after the first empty list. Recheck while
            // held, but only stop currently active jobs with verified ownership.
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            if(!prefs.StrictPause||quit)return;
            if(HasRunningDownloads()||!Paused){
                await ToggleDownloads(requestStop:true);
                tasks=(await client.List()).ToDictionary(t=>t.hash);
            }
            pausePending=!Paused||HasRunningDownloads();
        }catch{pausePending=true;}
        finally{checkingPause=false;pauseRetry=Environment.TickCount64+15000;}
        if(pausePending)status.Text="未确认全部暂停，请检查内置下载器";
    }
    void SetStrictPause(bool enable){
        try{
            if(checkingPause||working||busy||directPlanning||directWorking||switchRunning||updating){
                MessageBox.Show(this,"操作进行中，网络策略未更改，请稍后重试。");return;
            }
            prefs.StrictPause=enable;
            try{prefs.Save();}catch{prefs.StrictPause=!enable;throw;}
            if(!enable)proxyConflict=false;
            pausePending=enable;pauseRetry=0;
            InterruptNetwork();checkAgain=DateTime.MinValue;UpdateHead();
            modeHint.Text=enable?"严格暂停 · 见设置":"";
            status.Text=enable?"正在核实暂停状态":"已解除严格暂停";
        }catch{if(!IsDisposed)MessageBox.Show(this,"未能确认网络设置，请检查下载器和暂停状态。");}
    }
    readonly LinkWatch link=new();
    int linkRevision,seenRevision;
    bool readingLink;
    long linkDue;
    bool CanCheckSources=>StableLink||!proxyConflict&&!prefs.StrictPause&&Environment.TickCount64>=retryLookup;
    long retryLookup;
    bool StableLink=>!proxyConflict&&!prefs.StrictPause&&(testing||seenRevision==Volatile.Read(ref linkRevision)&&link.Ready(Environment.TickCount64));
    void NetworkChangeSetup(){
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged+=AddressChanged;
        Disposed+=(_,_)=>System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged-=AddressChanged;
        _=CheckLink();
    }
    void AddressChanged(object? sender,EventArgs e)=>Interlocked.Increment(ref linkRevision);
    void InterruptNetwork(){
        ResetSwitchWatch(lostPoll:true);
        recovery.Clear();speeds.Interrupt();dynamicSlots.Reset();slowCredit.Clear();
        extraSlots=0;starvedSince=-1;nextTune=0;
        foreach(var item in DirectPlanStore.Data.Queue){
            item.LastProgressUtc=default;item.WaitingFor="";
        }
    }
    async Task CheckLink(){
        if(readingLink||Environment.TickCount64<linkDue&&seenRevision==Volatile.Read(ref linkRevision))return;
        readingLink=true;
        try{
            int revision=Volatile.Read(ref linkRevision);
            var sample=await Task.Run(LinkState.Read);
            if(quit||IsDisposed)return;
            if(link.Update(sample,Environment.TickCount64,revision!=seenRevision)){
                InterruptNetwork();checkAgain=DateTime.MinValue;
                retryLookup=Environment.TickCount64+60000;
                nextView=DateTime.MinValue;
            }
            seenRevision=revision;
            linkDue=Environment.TickCount64+3000;
        }finally{readingLink=false;}
    }
}
