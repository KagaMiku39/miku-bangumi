partial class Desk {
    internal void ExerciseSourceBrowser(){
        VerifySources();
        bool closed=false;
        ShowInTaskbar=false;Opacity=0;Show();
        try{
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(w=>w.Visible&&w.Modal&&w.Text=="资源站");
                var close=dialog.Controls.OfType<Button>().Single(b=>b.Text=="关闭");
                DesktopTests.Check(close.CanSelect&&dialog.ClientRectangle.Contains(close.Bounds),
                    "owned modal source browser has a visible close button");
                close.PerformClick();
                // ShowDialog hides the form after the click callback returns.
                closed=dialog.DialogResult==DialogResult.Cancel;
                if(!closed)dialog.Close();
            }));
            SourceBrowser(this);
            DesktopTests.Check(closed,"source browser entry opens and closes via footer");
        }finally{Hide();}
    }
    internal static void VerifySources(){
        string[] hosts=["yuc.wiki","bgm.tv","nyaa.si","share.dmhy.org","animes.garden","mikanani.me","anibt.net",
            "share.acgnx.se","www.kisssub.org","bangumi.moe","www.comicat.org","subsplease.org","www.erai-raws.info",
            "acg.rip","www.tsdm39.com","thepiratebay.org"];
        DesktopTests.Check(SourceSites.Select(s=>s.Link).SequenceEqual(hosts.Select(h=>"https://"+h+(h=="thepiratebay.org"?"/index.html":"/")))&&
            SourceSites.Select(s=>s.Name).Distinct().Count()==16,"sixteen unique fixed resource homepages");
        DesktopTests.Check(SourceSites.Single(s=>s.Name=="天使动漫") is {Group:"综合",Tag:"社区"} forum&&
            forum.Use.StartsWith("动漫资讯与讨论")&&forum.Use.Contains("百度网盘"),"forum first, registered cloud shares secondary");
        foreach(int dpi in new[]{96,120,144,192}){
            int attempts=0;
            string? opened=null;
            using var f=SourceDialog(new Size(768,720),dpi,url=>{
                if(++attempts==1)throw new InvalidOperationException();
                opened=url;
            });
            f.ShowInTaskbar=false;f.Opacity=0;f.Show();
            var list=f.Controls.OfType<Panel>().Single();
            var sites=list.Controls.OfType<Button>().ToArray();
            var controls=list.Controls.Cast<Control>().ToArray();
            DesktopTests.Check(controls.OfType<Label>().Where(l=>l.Font.Bold).Select(l=>l.Text)
                .SequenceEqual(["资料","种子 · 动画","种子 · 字幕","综合","其他"])&&
                sites.Select(b=>b.Text).SequenceEqual(SourceSites.Select(s=>s.Name)),"source groups and site order");
            DesktopTests.Check(!list.HorizontalScroll.Visible&&controls.All(c=>c.Left>=0&&c.Right<=list.ClientSize.Width)&&
                !controls.Any(a=>controls.Any(b=>a!=b&&a.Bounds.IntersectsWith(b.Bounds)))&&
                f.Controls.Cast<Control>().All(c=>c==list||!c.Bounds.IntersectsWith(list.Bounds)),"source layout fits viewport");
            foreach(var (b,s) in sites.Zip(SourceSites)){
                var description=controls.OfType<Label>().Single(l=>l.Text==s.Use);
                DesktopTests.Check(list.ClientRectangle.Contains(description.Bounds)&&b.Focused&&list.ClientRectangle.Contains(b.Bounds)&&b.AccessibilityObject.Name==s.Name&&
                    b.AccessibleDescription!.Contains(s.Link)&&b.AccessibleDescription.Contains(s.Use),"keyboard and accessible source "+s.Name);
                f.SelectNextControl(b,true,true,true,true);
            }
            sites[^1].Focus();
            var enter=Message.Create(sites[^1].Handle,0x100,(IntPtr)Keys.Enter,IntPtr.Zero);
            sites[^1].PreProcessMessage(ref enter);
            DesktopTests.Check(f.Visible&&sites[^1].Focused&&f.Controls.OfType<Label>().Any(l=>l.Text.Contains("重试")),"browser failure permits retry");
            sites[^1].PreProcessMessage(ref enter);
            DesktopTests.Check(!f.Visible&&opened==SourceSites[^1].Link&&attempts==2,"retry opens only selected link and closes");
        }
    }
}
