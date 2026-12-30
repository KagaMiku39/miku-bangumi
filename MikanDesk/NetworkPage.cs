partial class Desk {
    static string ConnectionText(LinkState state){
        if(state.Internet!=true)return state.Internet==false?"系统未确认联网":"连接状态未知";
        string link=state.Wifi?"Wi-Fi 已连接":"已连接";
        return link+((state.Cost&0xF0006)!=0?"（按流量计费）":state.Cost==1?"（非按流量计费）":"（费用未知）");
    }
    SwitchBox NetworkPage(Panel page){
        Say(page,"网络与代理",24,0,192,34,true);
        var stateText=Say(page,"",220,0,406,34);
        stateText.TextAlign=ContentAlignment.MiddleRight;
        var summary=Say(page,"",24,35,602,27);
        Put(page,new Panel{BackColor=soft},24,68,602,1);
        var toggle=Put(page,new SwitchBox{Text="严格暂停",AccessibleName="严格暂停",Checked=prefs.StrictPause},24,74,176,34);
        var hint=Say(page,"",212,74,414,34);
        void Describe(){
            stateText.Text=prefs.StrictPause?"当前：严格暂停已开启":"当前：严格暂停未开启";
            if(toggle.Checked!=prefs.StrictPause)stateText.Text+=toggle.Checked?" · 待开启":" · 待解除";
            hint.Text=toggle.Checked==prefs.StrictPause?"更改后点击「保存」生效":
                toggle.Checked?"保存后暂停内置下载，外部下载器请单独暂停":"保存后解除，仍需手动点「继续全部」";
            toggle.AccessibleDescription=stateText.Text+"。"+hint.Text+"。不影响外部下载器。";
        }
        toggle.CheckedChanged+=(_,_)=>Describe();
        Describe();
        var basic=Say(page,"开启后暂停内置下载，阻止新增和启动任务、自动检索及登录恢复。\n外部下载器请单独暂停。解除后，需手动点「继续全部」。\n无需配置代理或公网 IP。直连时，对方可能看到你的公网 IP。",24,110,602,82);
        var details=Say(page,"",24,108,602,90);
        details.Visible=false;
        string proxy="未知",route="内置下载器未运行，配置未知";
        void RefreshText(){
            summary.Text=$"{ConnectionText(link.State)}    ·    内置下载器代理：{proxy}";
            details.Text=link.State.Label+"（热点可能显示非计量）· 检索和元数据按来源走系统代理或直连\n"+
                route.Replace("\n"," · ")+"\n代理生效时开关才适用。内置控制仅走本机。VPN、TUN 和外部下载器请单独检查。\n"+
                "Tracker、DHT、Peer、Web Seed 实际出口未知。直连可能暴露公网 IP。";
        }
        RefreshText();
        bool expanded=false;
        SoftButton expand=null!;
        expand=Command(page,"查看技术详情",24,200,160,()=>{
            expanded=!expanded;
            basic.Visible=!expanded;
            details.Visible=expanded;
            expand.AccessibleName=expand.Text=expanded?"收起技术详情":"查看技术详情";
            RefreshText();
        });
        expand.Quiet=true;
        expand.AccessibleName=expand.Text;
        expand.PrimaryAction=false;
        bool loading=false;
        page.VisibleChanged+=async(_,_)=>{
            if(!page.Visible||page.IsDisposed||loading)return;
            loading=true;
            try{
                proxy="未知";route="内置下载器未运行，配置未知";
                if(!testing&&Downloader.Running()){
                    proxy="读取中";route="正在读取下载器配置…";RefreshText();
                    (proxy,route)=await client.RouteDetails();
                }
            }catch{proxy="未知";route="无法读取内置下载器配置";}
            finally{loading=false;}
            if(!page.IsDisposed&&!quit)RefreshText();
        };
        return toggle;
    }
}
