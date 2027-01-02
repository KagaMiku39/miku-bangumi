partial class Desk {
    // 同一族共用一个形状，族内用颜色与填充深浅区分：下载条目都是同一个
    // 箭头，追番条目都是同一颗收藏星，实心与描边只是填充不同。
    internal void ExerciseMenuMarks(){
        // Entries drawn as a radio dot are skipped: they share one mark on purpose.
        string[] radio=["自动","限速","全速","只追最新集"];
        var menus=new (string Name,string[] Items)[]{
            ("calendar",["追番并下最新集","取消追番","仅下载最新集","追番并选集…","下载全集…","Bangumi 搜索"]),
            ("downloads",["播放   Enter","停止边看（恢复普通下载）","暂停所选","继续所选","外部下载…","换下载器…","复制原目录","打开目录","移除任务…","移除并删除文件…"]),
            ("cover",["只追最新集","选集下载…","仅此番下载计划…","取消追番"]),
            ("folder card",["浏览文件夹","打开目录"]),
            ("tray",["打开窗口","追番动态","显示悬浮窗","隐藏悬浮窗","自动","限速","全速","下载目录","添加磁链…","动漫花园","设置","退出"]),
            ("floating",["打开米库追番","追番动态","缩为小球","展开悬浮窗","展开详情","收起详情","隐藏悬浮窗","退出米库追番"]),
            ("local folder",["打开下载目录","修改下载路径…","扫描已有番剧"])};
        foreach(var (name,items) in menus){
            var keys=items.Where(t=>!radio.Contains(t))
                .Select(t=>{var m=TrayRenderer.Mark(t);return (m.Glyph,m.Ink,m.Solid,m.Bars);}).ToArray();
            DesktopTests.Check(keys.All(k=>k.Ink!=TrayRenderer.Tone.Quiet||k.Glyph!="\uE8A7"),
                $"the {name} menu has no generic fallback");
            DesktopTests.Check(keys.Length>0&&keys.Distinct().Count()==keys.Length,
                $"the {name} menu tells its entries apart");
        }
        var open=TrayRenderer.Mark("打开目录");
        DesktopTests.Check(open==TrayRenderer.Mark("下载目录")&&open==TrayRenderer.Mark("打开下载目录")&&
            open.Glyph!=TrayRenderer.Mark("浏览文件夹").Glyph&&open.Ink==TrayRenderer.Tone.Accent,
            "system folder actions share a mark distinct from in-app browsing");
        DesktopTests.Check(TrayRenderer.Mark("取消追番").Glyph=="\uE8D9"&&
            TrayRenderer.Mark("暂停所选").Ink!=TrayRenderer.Tone.Rose&&
            TrayRenderer.Mark("停止边看（恢复普通下载）").Glyph!=TrayRenderer.Mark("退出").Glyph,
            "unfavorite, pause, leave streaming and application exit have different meanings");
        DesktopTests.Check(TrayRenderer.Mark("Bangumi 搜索").Ink==TrayRenderer.Tone.Violet&&
            TrayRenderer.Mark("换下载器…").Ink==TrayRenderer.Tone.Sky,
            "search and download controls have distinct colors");
        var rows=jobs.ContextMenuStrip!.Items.Cast<ToolStripItem>().ToArray();
        DesktopTests.Check(rows[^3] is ToolStripSeparator&&rows[^2].Text=="移除任务…"&&rows[^1].Text=="移除并删除文件…",
            "downloads group removal commands at the end");
        using(var menu=new TrayStrip()){
            var check=new ToolStripMenuItem("只追最新集"){Tag=1,Checked=true};
            menu.Items.Add(check);
            menu.PrepareLayout();
            if(menu.Renderer is TrayRenderer renderer){
                using var surface=new Bitmap(check.Width,check.Height);
                using var canvas=Graphics.FromImage(surface);
                Color Dot(bool enabled){
                    check.Enabled=enabled;
                    canvas.Clear(menu.BackColor);
                    renderer.DrawMenuItemBackground(new ToolStripItemRenderEventArgs(canvas,check));
                    return surface.GetPixel(menu.LogicalToDeviceUnits(23),check.Height/2);
                }
                var normal=Dot(true);var disabled=Dot(false);
                DesktopTests.Check(disabled.ToArgb()!=normal.ToArgb()&&disabled.ToArgb()!=menu.BackColor.ToArgb()&&
                    Math.Abs(disabled.R-disabled.G)<24&&check.Checked,
                    "disabled latest-only selection stays checked with a muted dot");
            }
        }
        string[] downloads=["仅下载最新集","选集下载…","仅此番下载计划…","下载全集…","外部下载…"];
        DesktopTests.Check(downloads.All(t=>TrayRenderer.Mark(t).Glyph=="~"),
            "every download entry draws the same arrow");
        DesktopTests.Check(downloads.All(t=>TrayRenderer.Mark(t).Ink==TrayRenderer.Tone.Sky),
            "every download entry uses the same blue ink");
        // The two entries that share the calendar menu, and the two that share
        // the cover menu, must differ in both dimensions or they read alike.
        foreach(var pair in new[]{new[]{"仅下载最新集","下载全集…"},new[]{"选集下载…","仅此番下载计划…"}}){
            var a=TrayRenderer.Mark(pair[0]);var b=TrayRenderer.Mark(pair[1]);
            DesktopTests.Check(a.Solid!=b.Solid&&a.Bars!=b.Bars,
                $"the {pair[0]} and {pair[1]} marks differ in fill and in bar count");
        }
        var shapes=downloads.Select(t=>{var m=TrayRenderer.Mark(t);return (m.Solid,m.Bars);}).ToArray();
        DesktopTests.Check(shapes.Distinct().Count()==shapes.Length,
            "the download entries differ by fill and bar count, not by colour");
        DesktopTests.Check(TrayRenderer.Mark("追番并下最新集").Glyph=="\uE735"&&
            TrayRenderer.Mark("追番并选集…").Glyph=="\uE734"&&
            TrayRenderer.Mark("追番并下最新集").Ink==TrayRenderer.Mark("追番并选集…").Ink,
            "the follow entries share one star and differ only in fill");
        DesktopTests.Check(TrayRenderer.Mark("取消追番").Ink==TrayRenderer.Tone.Rose&&
            TrayRenderer.Mark("退出").Ink==TrayRenderer.Tone.Rose,
            "the destructive entries carry the red ink");
        DesktopTests.Check(TrayRenderer.Mark("播放   Enter").Glyph==TrayRenderer.Mark("播放 Enter").Glyph&&
            TrayRenderer.Mark("播放   Enter").Glyph!="\uE8A7",
            "menu text is matched on its collapsed form");
    }
}
