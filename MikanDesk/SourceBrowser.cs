partial class Desk {
    // Only open a fixed HTTPS page after a click. Never pass a query or a local path.
    static readonly (string Name,string Link)[] SourceSites=[
        ("Nyaa","https://nyaa.si/"),("动漫花园",Dmhy),("AnimeGarden","https://animes.garden/"),
        ("末日动漫","https://share.acgnx.se/"),("爱恋动漫","https://www.kisssub.org/"),("Bangumi.moe","https://bangumi.moe/"),
        ("SubsPlease","https://subsplease.org/"),("Erai-raws","https://www.erai-raws.info/"),("ACG.RIP","https://acg.rip/"),
        ("漫猫 · 备用","https://www.comicat.org/"),("天使动漫","https://www.tsdm39.com/"),("海盗湾","https://thepiratebay.org/index.html")
    ];
    void SourceBrowser(Form owner){
        using var f=Dialog("资源站",590,366);
        using var help=new ToolTip{ShowAlways=true};
        Say(f,"自动检索",24,12,215,30,true);
        Say(f,"其他站点",24,151,240,30,true);
        var hint=Say(f,"点击站名，在浏览器打开",24,304,414,36);
        for(int i=0;i<SourceSites.Length;i++){
            var (name,link)=SourceSites[i];
            var button=Command(f,name,24+i%3*184,50+(i%6)/3*46+i/6*139,174,()=>{
                try{Open(link);}
                catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException){
                    hint.Text="未能打开浏览器";return;
                }
                f.Close();
            });
            help.SetToolTip(button,name=="漫猫 · 备用"?"爱恋动漫不可用时自动接替\n"+link:link);
            button.AccessibleDescription=link;
        }
        Command(f,"关闭",456,304,110,f.Close);
        ScaleDialog(f);f.ShowDialog(owner);
    }
}
