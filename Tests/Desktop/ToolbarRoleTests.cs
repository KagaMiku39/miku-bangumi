partial class Desk {
    // The library toolbar opens batch management instead of a direct
    // unsubscribe action; its management row carries the selection and danger
    // actions. Each page still keeps one filled primary, and delete plus batch
    // unsubscribe are the only rose danger actions.
    internal void ExerciseToolbarRoles(){
        DesktopTests.Check(jobActions.Count(b=>b.BackColor==aqua&&b.ForeColor==Color.White)==1&&
            shelfActions.Count(b=>b.BackColor==aqua&&b.ForeColor==Color.White)==1,
            "each page keeps exactly one filled primary action");
        DesktopTests.Check(jobActions.Count(b=>b.BackColor==rose&&b.ForeColor==pink)==1&&
            shelfActions.Count(b=>b.BackColor==rose&&b.ForeColor==pink)==0&&
            manageActions.Count(b=>b.BackColor==rose&&b.ForeColor==pink)==1,
            "delete and batch unsubscribe are the only rose danger actions");
        DesktopTests.Check(jobActions.All(b=>!b.Quiet)&&shelfActions.All(b=>!b.Quiet)&&manageActions.All(b=>!b.Quiet),
            "no toolbar action hides its fill behind a hover");
        // dayBox is a picker that carries its caption instead of a glyph.
        var shelfButtons=shelfActions.Where(b=>b!=dayBox).ToArray();
        DesktopTests.Check(jobActions.Where(b=>b.Symbol.Length>0).Select(b=>b.Symbol).OrderBy(s=>s,StringComparer.Ordinal)
                .SequenceEqual(new[]{"\uE710","\uE713","\uE896","\uED25"})&&
            shelfButtons.Select(b=>b.Symbol).SequenceEqual(new[]{"\uE896","\uE762","\uED25"})&&
            manageActions.Select(b=>b.Symbol).SequenceEqual(new[]{"","","\uE8F8"}),
            "only the plan, manage, batch unfollow, folder, settings and magnet actions carry a glyph");
        DesktopTests.Check(jobActions[0].Symbol.Length==0&&jobActions[1].Symbol.Length==0&&
            jobActions[2].Symbol.Length==0&&selectJobs.Symbol.Length==0&&
            selectAllShelf.Symbol.Length==0&&invertShelf.Symbol.Length==0,
            "delete, start, pause, select-all and invert stay text only");
    }
    // One name for the plan window: both toolbars open it under the same label
    // and the old one is gone. The cover menu entry is renamed in the same
    // change; it is built per poster and is checked on screen.
    internal void ExercisePlanNaming(){
        DesktopTests.Check(planButton.Text=="下载计划"&&jobActions.Any(b=>b.Text=="下载计划")&&
            !jobActions.Any(b=>b.Text=="下载选项")&&!shelfActions.Any(b=>b.Text=="下载选项"),
            "both toolbars name the plan entry the same way");
    }
}
