// A small, reversible upload trial when the existing ceiling is saturated.
// This never changes download limits, connection settings or the job count.
sealed class IdleUpload {
    internal const int Base=256*1024,Trial=320*1024;
    long start=-1,nextTrial,lastSample=-1;
    int samples;
    double sumDown,sumUp,baseline;
    bool boosted;
    void ClearWindow(){start=-1;samples=0;sumDown=sumUp=0;}
    internal void Reset(){boosted=false;ClearWindow();lastSample=-1;}
    internal int Observe(bool eligible,long now,long down,long up){
        if(!eligible){Reset();return Base;}
        if(lastSample>=0&&now-lastSample>15000)Reset();
        if(now<nextTrial)return Base;
        lastSample=now;
        if(start<0)start=now;
        sumDown+=down;sumUp+=up;samples++;
        if(now-start>=(boosted?60000:30000)&&samples>=5){
            double rate=sumDown/samples,upload=sumUp/samples;
            if(!boosted){
                if(upload>=Base*.90&&rate>0){baseline=rate;boosted=true;}
            }else if(rate<baseline*1.05||upload<=Base){
                boosted=false;nextTrial=now+600000;
            }
            ClearWindow();
        }
        return boosted?Trial:Base;
    }
}
