// Full-speed only. Probe the native queue limit, never start, pause or reorder a torrent.
sealed class AdaptiveSlots {
    const int Start=4;
    const long Low=32*1024;
    int slots=Start,previousSlots;
    long window=-1,last=-1,nextProbe;
    double speedSum,reference;
    int samples,starvedSamples;
    internal int Limit(int cap)=>Math.Min(slots,cap);
    void ClearWindow(long now){
        window=last=now;speedSum=0;samples=starvedSamples=0;
    }
    internal void Reset(){
        slots=Start;previousSlots=0;reference=0;nextProbe=0;ClearWindow(-1);
    }
    internal void Observe(IEnumerable<Transfer> tasks,int cap,long now){
        // Fetching magnet metadata occupies a native queue slot even at 0 B/s.
        // Count it only for tuning, never as a playable or transferring episode.
        var queue=tasks.Where(t=>SlotPolicy.Backlog(t)||t.state=="metaDL"&&t.progress<1).ToArray();
        if(queue.Length<=Start||cap<=Start){Reset();return;}
        var active=queue.Where(t=>t.state!="queuedDL").ToArray();
        if(active.Length==0||active.Length<Math.Min(slots,queue.Length)){
            // qB can spend a few seconds promoting or checking a new torrent.
            // Ignore that partial sample, keeping the baseline until the gap timeout.
            if(last>=0&&(now<last||now-last>10000)){ClearWindow(-1);previousSlots=0;}
            return;
        }
        if(window<0||now-last>10000||now<last){
            ClearWindow(now);previousSlots=0;
        }else if(now-last<1000)return;
        last=now;
        samples++;
        speedSum+=active.Sum(t=>t.dlspeed);
        if(active.Count(t=>t.dlspeed<Low)*2>=active.Length)starvedSamples++;
        if(now-window<20000||samples<5)return;
        double mean=speedSum/samples;
        bool slow=starvedSamples*3>=samples*2||mean<512*1024;
        ClearWindow(now);
        if(previousSlots>0){
            // Require a measurable gain. Keep productive jobs even if the rate
            // is flat, but back off when the added slots are idle or speeds fall.
            bool gain=mean>=reference*1.08+64*1024;
            bool drop=reference>512*1024&&mean<reference*0.8;
            bool idleTail=active.All(t=>t.priority>0&&(t.priority<=previousSlots||t.dlspeed<Low));
            if(drop||(!gain&&idleTail&&!slow)){
                slots=previousSlots;previousSlots=0;nextProbe=now+60000;return;
            }
            previousSlots=0;
            if(!gain&&!slow){nextProbe=now+60000;return;}
        }
        if(now<nextProbe||slots>=cap||queue.Length<=slots||!queue.Any(t=>t.state=="queuedDL"))return;
        previousSlots=slots;reference=mean;
        slots=Math.Min(Math.Min(cap,queue.Length),slots+2);
    }
}
