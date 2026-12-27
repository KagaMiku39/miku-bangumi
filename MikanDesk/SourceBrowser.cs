partial class Desk {
    // Only open a fixed HTTPS page after a click. Never pass a query or a local path.
    static readonly (string Name,string Link)[] SourceSites=[
        ("Nyaa","https://nyaa.si/"),("动漫花园",Dmhy),("AnimeGarden","https://animes.garden/"),
        ("蜜柑计划","https://mikanani.me/"),("AniBT","https://anibt.net/"),
        ("末日动漫","https://share.acgnx.se/"),("爱恋动漫","https://www.kisssub.org/"),("Bangumi.moe","https://bangumi.moe/"),
        ("SubsPlease","https://subsplease.org/"),("Erai-raws","https://www.erai-raws.info/"),("ACG.RIP","https://acg.rip/"),
        ("漫猫 · 备用","https://www.comicat.org/"),("天使动漫","https://www.tsdm39.com/"),("海盗湾","https://thepiratebay.org/index.html")
    ];
    Form? sourceWindow;
    void SourceBrowser(Form owner){
        // Keep one window per owner. A modal add dialog may own its own list
        // while the main window and its existing list are disabled by Windows.
        if(owner.OwnedForms.FirstOrDefault(w=>w is Sheet&&w.Text=="资源站"&&!w.IsDisposed) is {} existing){
            existing.Activate();return;
        }
        const int autoSites=8;
        var f=Dialog("资源站",590,382);
        Say(f,"自动检索",24,12,215,30,true);
        Say(f,"其他站点",24,188,240,30,true);
        var hint=Say(f,"点击站名，在浏览器打开",24,322,414,36);
        void Group(int from,int to,int top){
            for(int i=from;i<to;i++){
                var (name,link)=SourceSites[i];
                int column=i-from;
                var button=Command(f,name,24+column%3*184,top+column/3*46,174,()=>{
                    try{Open(link);}
                    catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException){
                        hint.Text="未能打开浏览器";return;
                    }
                    f.Close();
                });
                button.AccessibleDescription=link;
            }
        }
        Group(0,autoSites,48);
        Group(autoSites,SourceSites.Length,224);
        Command(f,"关闭",456,322,110,f.Close);
        ScaleDialog(f);
        void CloseWhenHidden(object? sender,EventArgs e){
            if(!owner.Visible&&!f.IsDisposed)f.Close();
        }
        owner.VisibleChanged+=CloseWhenHidden;
        f.Disposed+=(_,_)=>{
            owner.VisibleChanged-=CloseWhenHidden;
            if(sourceWindow==f)sourceWindow=null;
        };
        if(owner==this)sourceWindow=f;
        try{
            f.Load+=(_,_)=>{
                var area=Screen.FromControl(owner).WorkingArea;
                f.Location=new Point(
                    Math.Clamp(owner.Left+(owner.Width-f.Width)/2,area.Left,Math.Max(area.Left,area.Right-f.Width)),
                    Math.Clamp(owner.Top+(owner.Height-f.Height)/2,area.Top,Math.Max(area.Top,area.Bottom-f.Height)));
            };
            f.StartPosition=FormStartPosition.Manual;
            f.Show(owner);
        }catch{f.Dispose();throw;}
    }
}
