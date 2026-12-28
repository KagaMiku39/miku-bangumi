// Speeds here are bytes per second. Tracker counts are used only for discovery.
sealed class SourceTrial {
    internal const int PartialSeconds=180;
    internal const int WindowMs=30000;
    internal static bool Supported(Job j)=>!j.Local&&j.MainVideo==null&&j.Episode>0&&j.Origin is
        JobOrigin.AutoFollow or JobOrigin.DirectSelection or JobOrigin.ManualPlan or JobOrigin.Backfill;
    internal static bool Running(Transfer? t)=>t is {progress:>=0 and <1,dl_limit:0 or -1,
        downloaded:>=0,completed:>=0,downloaded_session:>=0,
        state:"downloading" or "stalledDL" or "metaDL"}&&(t.amount_left>0||t.state=="metaDL");
    internal static bool Weak(Transfer? t,double? rate,int floor)=>Running(t)&&rate is >=0&&
        rate<floor&&t!.dlspeed<floor*1048576L&&DirectSwitchEngine.HasData(t);
    internal static bool Faster(long before,long oldRate,long newRate,long oldLeft,long newLeft,int tier,int floor){
        if(before<0||oldRate<0||newRate<=0||oldLeft<=0||newLeft<0)return false;
        double current=Math.Max(before,oldRate);
        if(current>=floor*1048576d)return false;
        if(tier is 1 or 2){
            if(!DirectSpeeds.Beats(current/1048576d,newRate/1048576d,tier,floor))return false;
        }else if(newRate<Math.Max(current*1.20,current+65536))return false;
        return current*newLeft<.90*newRate*oldLeft;
    }

    // A rolling comparison can recover from cold peer discovery. Do not count
    // checking/queue time, UI stalls, connection failures or counter resets.
    readonly Queue<(long Time,long Old,long New)> samples=new();
    long last=-1,oldBytes,newBytes;
    internal void Reset(){samples.Clear();last=-1;}
    internal bool Wins(DirectSwitch change,Transfer old,Transfer next,long now){
        if(last>=0&&(now-last>10000||now<last||old.downloaded<oldBytes||next.downloaded<newBytes))Reset();
        last=now;oldBytes=old.downloaded;newBytes=next.downloaded;
        bool done=next.progress==1&&next.amount_left==0;
        bool downloading=next.state is "downloading" or "stalledDL" or "forcedDL";
        bool seeding=next.state is "stoppedUP" or "uploading" or "stalledUP" or "queuedUP" or "pausedUP";
        bool partial=next.progress is >=0 and <1&&next.amount_left>0;
        if(next.downloaded<=0||!(downloading&&(partial||done)||seeding&&done)){
            Reset();return false;
        }
        samples.Enqueue((now,oldBytes,newBytes));
        while(samples.Count>1&&samples.ElementAt(1).Time<=now-WindowMs)samples.Dequeue();
        var first=samples.Peek();
        long ms=now-first.Time;
        if(ms<WindowMs&&!done)return false;
        if(!done&&next.state=="stalledDL")return false;
        // A completed torrent may finish between polls. Use a conservative
        // lower bound from submission when there is no full measurement window.
        long newRate=ms<WindowMs?(long)(next.downloaded/Math.Max(1,(DateTime.UtcNow-change.AttemptUtc).TotalSeconds)):
            (long)((newBytes-first.New)*1000d/ms);
        long oldRate=ms<=0?0:(long)((oldBytes-first.Old)*1000d/ms);
        return Faster(change.OriginalRate,Math.Max(oldRate,old.dlspeed),newRate,
            old.state=="metaDL"&&old.amount_left<=0?Math.Max(1,change.OldJob.Size):old.amount_left,next.amount_left,change.LowerTier,change.Floor);
    }
}

sealed class WeakRun {
    readonly Dictionary<string,(long Start,long Last,long Bytes)> runs=new();
    internal void Reset()=>runs.Clear();
    internal bool Observe(string hash,Transfer? t,bool valid,long now){
        if(!valid||t==null){runs.Remove(hash);return false;}
        var start=runs.TryGetValue(hash,out var r)&&now-r.Last is >=0 and <=10000&&t.downloaded>=r.Bytes?r.Start:now;
        runs[hash]=(start,now,t.downloaded);
        return now-start>=SourceTrial.PartialSeconds*1000;
    }
    internal bool Ready(string hash,long now)=>runs.TryGetValue(hash,out var r)&&now-r.Last is >=0 and <=10000&&
        r.Last-r.Start>=SourceTrial.PartialSeconds*1000;
}
