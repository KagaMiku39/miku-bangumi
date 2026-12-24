partial class Desk {
    // Every menu entry carries its own glyph and its own ink, so two actions
    // that both say "download" never look the same and no menu repeats an icon.
    internal void ExerciseMenuMarks(){
        // Entries drawn as a radio dot are skipped: they share one mark on purpose.
        string[] radio=["自动","限速","全速","只追最新集"];
        var menus=new (string Name,string[] Items)[]{
            ("calendar",["追番并下最新集","取消追番","仅下载最新集","追番并选集…","下载全集…","Bangumi 搜索"]),
            ("downloads",["播放   Enter","暂停所选","继续所选","外部下载…","换下载器…","复制原目录","打开目录"]),
            ("cover",["只追最新集","选集下载…","仅此番下载计划…","取消追番"]),
            ("folder card",["浏览文件夹","打开目录"]),
            ("tray",["打开窗口","显示悬浮窗","隐藏悬浮窗","自动","限速","全速","下载目录","添加磁链…","动漫花园","设置","退出"]),
            ("floating",["打开米库追番","缩为小球","展开悬浮窗","展开详情","收起详情","隐藏悬浮窗","退出米库追番"]),
            ("local folder",["打开下载目录","修改下载路径…","扫描已有番剧"])};
        foreach(var (name,items) in menus){
            var marks=items.Where(t=>!radio.Contains(t)).Select(t=>TrayRenderer.Mark(t).Glyph).ToArray();
            DesktopTests.Check(marks.Length>0&&marks.Distinct().Count()==marks.Length,
                $"the {name} menu gives every entry its own glyph");
        }
        string[] downloads=["仅下载最新集","选集下载…","仅此番下载计划…","下载全集…","外部下载…","下载目录","打开下载目录"];
        DesktopTests.Check(downloads.Select(t=>TrayRenderer.Mark(t).Glyph).Distinct().Count()>=6,
            "the download entries are drawn with distinct icons");
        DesktopTests.Check(TrayRenderer.Mark("下载全集…").Glyph.Length==0,
            "the whole-season entry keeps its hand-drawn icon");
        DesktopTests.Check(TrayRenderer.Mark("取消追番").Ink==TrayRenderer.Tone.Rose&&
            TrayRenderer.Mark("退出").Ink==TrayRenderer.Tone.Rose,
            "the destructive entries carry the rose ink");
        DesktopTests.Check(TrayRenderer.Mark("追番并下最新集").Ink==TrayRenderer.Tone.Amber&&
            TrayRenderer.Mark("追番并选集…").Ink==TrayRenderer.Tone.Amber,
            "the follow entries carry the amber ink");
        DesktopTests.Check(TrayRenderer.Mark("播放   Enter").Glyph==TrayRenderer.Mark("播放 Enter").Glyph&&
            TrayRenderer.Mark("播放   Enter").Glyph!="\uE8A7",
            "menu text is matched on its collapsed form");
    }
}
