partial class Desk {
    internal void ExerciseSourceBrowser(){
        bool inspected=false;
        ShowInTaskbar=false;Opacity=0;Show();
        try{
            BeginInvoke((Action)(()=>{
                var f=OwnedForms.Single(w=>w.Visible&&w.Modal&&w.Text=="资源站");
                var buttons=f.Controls.OfType<SoftButton>().ToArray();
                var close=buttons.Single(b=>b.Text=="关闭");
                var sites=buttons.Where(b=>b.Text!="关闭").ToArray();
                var labels=f.Controls.OfType<Label>().ToArray();
                DesktopTests.Check(sites.Any(b=>b.Text=="蜜柑计划"&&b.AccessibleDescription=="https://mikanani.me/"),
                    "resource sites list Mikan website");
                DesktopTests.Check(sites.Any(b=>b.Text=="AniBT"&&b.AccessibleDescription=="https://anibt.net/"),
                    "resource sites list AniBT website");
                DesktopTests.Check(sites.Append(close).All(b=>b.Left>=0&&b.Top>=0&&
                    b.Right<=f.ClientSize.Width&&b.Bottom<=f.ClientSize.Height),"resource site buttons fit inside dialog");
                bool overlap=false;
                for(int i=0;i<sites.Length;i++)
                    for(int j=i+1;j<sites.Length;j++)
                        if(sites[i].Bounds.IntersectsWith(sites[j].Bounds))overlap=true;
                DesktopTests.Check(!overlap&&sites.All(b=>b.Bottom<=close.Top-6)&&sites.All(b=>labels.All(l=>!b.Bounds.IntersectsWith(l.Bounds))),
                    "resource site buttons do not overlap each other, labels or footer");
                DesktopTests.Check(sites.Select(b=>b.Text).Distinct().Count()==sites.Length&&
                    sites.Select(b=>b.AccessibleDescription).Distinct().Count()==sites.Length,
                    "resource site names and fixed links are unique");
                inspected=true;
                f.Close();
            }));
            SourceBrowser(this);
            DesktopTests.Check(inspected,"resource site dialog inspected and closed");
        }finally{Hide();}
    }
}
