// Conservative B0 gate. This is only the decision function; no caller may
// switch a task unless every condition is true and the user enabled the option.
static class DirectSwitchPolicy {
    internal const double ZeroSeconds=120;
    internal static bool CanSwitch(bool enabled,Job? job,Transfer? task,DirectShadow.Outcome? seen,
        bool paused,bool working,bool planActive,int previousAttempts,bool candidateAlreadyUsed){
        if(!enabled||paused||working||planActive||previousAttempts!=0||candidateAlreadyUsed)return false;
        if(job==null||job.Local||job.Origin!=JobOrigin.AutoFollow)return false;
        if(task==null||task.progress>0||task.downloaded>0||task.state is not ("downloading" or "forcedDL" or "stalledDL"))return false;
        return seen!=null&&seen.Result=="active"&&seen.Bytes==0&&seen.FirstByteMs<0&&seen.ZeroSeconds>=ZeroSeconds;
    }
}
