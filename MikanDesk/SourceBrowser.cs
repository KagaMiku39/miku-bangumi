partial class Desk {
    // Each row is a fixed homepage. No search terms or local data leave the dialog.
    static readonly (string Group,string Name,string Use,string Tag,string Link)[] SourceSites=[
        ("资料","長門番堂","查看每季新番播出时间","排期","https://yuc.wiki/"),
        ("资料","Bangumi","查番剧条目、评分和讨论","评分","https://bgm.tv/"),
        ("种子 · 动画","Nyaa","查找多语种动画发布","磁力","https://nyaa.si/"),
        ("种子 · 动画","动漫花园","查找中文字幕动画","种子",Dmhy),
        ("种子 · 动画","AnimeGarden","聚合检索动画资源","磁力","https://animes.garden/"),
        ("种子 · 动画","蜜柑计划","查新番排期和动画种子","RSS","https://mikanani.me/"),
        ("种子 · 动画","AniBT","按番名查找动画资源","种子","https://anibt.net/"),
        ("种子 · 动画","末日动漫","浏览动画发布列表","种子","https://share.acgnx.se/"),
        ("种子 · 动画","爱恋动漫","查找字幕组动画发布","种子","https://www.kisssub.org/"),
        ("种子 · 动画","Bangumi.moe","按标签查找动画资源","种子","https://bangumi.moe/"),
        ("种子 · 动画","漫猫 · 备用","备用动画资源入口","种子","https://www.comicat.org/"),
        ("种子 · 字幕","SubsPlease","查看英文字幕版新番","发布组","https://subsplease.org/"),
        ("种子 · 字幕","Erai-raws","查找多语字幕版动画","发布组","https://www.erai-raws.info/"),
        ("综合","ACG.RIP","浏览动画、音乐等资源","综合","https://acg.rip/"),
        ("综合","天使动漫","动漫资讯与讨论（注册可看百度网盘分享）","社区","https://www.tsdm39.com/"),
        ("其他","海盗湾","浏览各类种子资源","非动画专属","https://thepiratebay.org/index.html")
    ];
    void SourceBrowser(Form owner){
        using var f=SourceDialog(Screen.FromControl(owner).WorkingArea.Size,owner.DeviceDpi,Open);
        f.ShowDialog(owner);
    }
    static Form SourceDialog(Size area,int dpi,Action<string> launch){
        int width=Math.Clamp(area.Width*96/dpi-24,354,550);
        int height=Math.Clamp(area.Height*96/dpi-72,270,566);
        var f=Dialog("资源站",width,height);
        bool hc=SystemInformation.HighContrast;
        var note=Say(f,"仅在浏览器中打开外部网站，不自动检索或下载。\n资料站只提供排期、评分等信息，不提供下载。",22,4,width-44,52);
        note.ForeColor=ink;
        f.AccessibleDescription=note.Text;
        var list=Put(f,new Panel{AutoScroll=true,AccessibleName="按用途选择站点",TabIndex=0},22,60,width-36,height-120);
        var hint=Say(f,"",22,height-52,width-144,44);
        hint.ForeColor=pink;
        var close=Put(f,new Button{Text="关闭",TabIndex=1,FlatStyle=FlatStyle.Flat,BackColor=soft},width-112,height-48,90,36);
        close.Click+=(_,_)=>f.Close();
        int y=0,rowWidth=list.Width-26;
        bool narrow=width<536;
        string group="";
        foreach(var site in SourceSites){
            if(group!=site.Group){
                group=site.Group;
                Say(list,group,0,y,rowWidth,36,true).ForeColor=accent;
                y+=36;
            }
            var b=Put(list,new Button{Text=site.Name,AccessibleName=site.Name,Cursor=Cursors.Hand,
                AccessibleDescription=$"{group}，{site.Use}，{site.Tag}。浏览器打开 {site.Link}",
                FlatStyle=FlatStyle.Flat,BackColor=soft},0,y,146,36);
            b.FlatAppearance.BorderSize=hc?1:0;
            b.FlatAppearance.BorderColor=hc?SystemColors.ControlText:accent;
            b.Enter+=(_,_)=>{
                b.FlatAppearance.BorderSize=2;
                // AutoScrollMargin is in device pixels. Include the description below the button.
                if(narrow)list.AutoScrollMargin=new Size(0,list.LogicalToDeviceUnits(32));
                list.ScrollControlIntoView(b);
            };
            b.Leave+=(_,_)=>b.FlatAppearance.BorderSize=hc?1:0;
            b.Click+=(_,_)=>{
                try{launch(site.Link);}
                catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException){
                    hint.Text="浏览器未打开，请重试";
                    b.Focus();
                    hint.AccessibilityObject.RaiseAutomationNotification(
                        System.Windows.Forms.Automation.AutomationNotificationKind.ActionAborted,
                        System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,hint.Text);
                    return;
                }
                f.Close();
            };
            var tag=Say(list,site.Tag,rowWidth-88,y+5,88,26);
            tag.TextAlign=ContentAlignment.MiddleCenter;
            tag.BackColor=mint;tag.ForeColor=accent;
            Say(list,site.Use,narrow?0:158,narrow?y+36:y,narrow?rowWidth:rowWidth-250,narrow?30:36).ForeColor=ink;
            y+=narrow?72:42;
        }
        ScaleDialog(f);
        if(hc){
            f.BackColor=SystemColors.Window;
            foreach(Control c in f.Controls.Cast<Control>().Concat(list.Controls.Cast<Control>())){
                c.BackColor=c is Button?SystemColors.Control:SystemColors.Window;
                c.ForeColor=c is Button?SystemColors.ControlText:SystemColors.WindowText;
            }
        }
        f.Shown+=(_,_)=>list.Controls.OfType<Button>().First().Focus();
        return f;
    }
}
