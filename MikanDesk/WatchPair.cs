using System.Security.Cryptography;
using System.Text;

// Only the digest crosses the control connection. A season pack can contain
// multiple episodes of identical size, so bind to the file offset as well.
static class WatchResource {
    internal static string Id(StreamTarget target){
        if(target.Hash.Length is not (40 or 64)||!target.Hash.All(char.IsAsciiHexDigit)
            ||target.FileOffset<0||target.FileSize<=0||target.FileOffset>long.MaxValue-target.FileSize)
            throw new ArgumentException("无效的同步资源");
        string key=FormattableString.Invariant($"miku-watch-v1/{target.Hash.ToLowerInvariant()}/{target.FileOffset}/{target.FileSize}");
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key)));
    }
}

enum WatchAction { Poll,Play,Pause,Seek,Buffer,Ready,Leave }
readonly record struct WatchCommand(long Sequence,WatchAction Action,long PositionMs=0);
readonly record struct WatchState(long Revision,long PositionMs,bool Playing,bool Connected,bool Closed);

// The host serializes commands. Each connection gets a fresh lease so a
// delayed read/disconnect cannot affect a later connection to the same guest.
sealed class WatchPair(StreamTarget target,TimeProvider clock) {
    readonly string resource=WatchResource.Id(target);
    readonly object gate=new();
    Guid guest,lease;
    long hostSequence,guestSequence,revision,positionTicks,started;
    bool requested,hostWaiting,guestWaiting,closed;
    bool Running=>requested&&!hostWaiting&&!guestWaiting&&lease!=Guid.Empty&&!closed;
    const long MaxPosition=TimeSpan.TicksPerDay*30/TimeSpan.TicksPerMillisecond;

    internal Guid Join(Guid identity,string digest){
        lock(gate){
            if(closed||identity==Guid.Empty||lease!=Guid.Empty||digest!=resource||
                (guest!=Guid.Empty&&identity!=guest))return Guid.Empty;
            guest=identity;
            guestSequence=0;
            guestWaiting=true;
            revision++;
            return lease=Guid.NewGuid();
        }
    }

    void Capture(){
        long now=clock.GetTimestamp();
        if(Running)positionTicks=Math.Min(MaxPosition*TimeSpan.TicksPerMillisecond,positionTicks+clock.GetElapsedTime(started,now).Ticks);
        started=now;
    }
    WatchState Snapshot()=>new(revision,positionTicks/TimeSpan.TicksPerMillisecond,Running,lease!=Guid.Empty,closed);
    internal WatchState State { get { lock(gate){Capture();return Snapshot();} } }

    internal void Disconnect(Guid connection){
        lock(gate){
            if(connection==Guid.Empty||connection!=lease)return;
            Capture();
            lease=Guid.Empty;
            requested=false;
            revision++;
        }
    }

    internal WatchState Host(WatchCommand command)=>Apply(null,command);
    internal WatchState Guest(Guid connection,WatchCommand command)=>Apply(connection,command);
    WatchState Apply(Guid? connection,WatchCommand command){
        lock(gate){
            bool remote=connection.HasValue;
            if(closed||lease==Guid.Empty&&command.Action!=WatchAction.Leave||
                remote&&(connection==Guid.Empty||connection!=lease))
                throw new InvalidOperationException("同步连接已失效");
            ref long last=ref (remote?ref guestSequence:ref hostSequence);
            if(command.Sequence<=last||!Enum.IsDefined(command.Action)||
                command.PositionMs is <0 or >MaxPosition)
                throw new InvalidDataException("无效的同步指令");
            last=command.Sequence;
            Capture();
            switch(command.Action){
                case WatchAction.Poll:return Snapshot();
                case WatchAction.Play:requested=true;break;
                case WatchAction.Pause:requested=false;break;
                case WatchAction.Seek:positionTicks=command.PositionMs*TimeSpan.TicksPerMillisecond;break;
                case WatchAction.Buffer:
                case WatchAction.Ready:
                    if(remote)guestWaiting=command.Action==WatchAction.Buffer;
                    else hostWaiting=command.Action==WatchAction.Buffer;
                    break;
                case WatchAction.Leave:
                    closed=true;
                    requested=false;
                    lease=Guid.Empty;
                    break;
            }
            revision++;
            return Snapshot();
        }
    }
}
