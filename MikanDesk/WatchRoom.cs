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

enum WatchAction : byte { Poll,Ready,Leave }
readonly record struct WatchCommand(long Sequence,WatchAction Action,long PositionMs=0);
readonly record struct WatchState(long Revision,long PositionMs,bool Playing,bool Connected,bool Closed);

sealed class WatchRoom(StreamTarget target) {
    internal const int Capacity=10;
    readonly string resource=WatchResource.Id(target);
    readonly object gate=new();
    readonly Dictionary<Guid,(Guid Identity,long Sequence)> seats=new();
    WatchState state;
    internal int Guests { get {lock(gate)return seats.Count;} }
    internal void Publish(long positionMs,bool playing){
        if(positionMs is <0 or >2592000000)throw new ArgumentOutOfRangeException(nameof(positionMs));
        lock(gate){
            if(!state.Closed)state=new(state.Revision+1,positionMs,playing,true,false);
        }
    }
    internal void Close(){
        lock(gate){
            state=new(state.Revision+1,state.PositionMs,false,false,true);
            seats.Clear();
        }
    }
    internal Guid Join(Guid identity,string digest){
        lock(gate){
            if(!state.Connected||identity==Guid.Empty||digest!=resource||seats.Count>=Capacity-1||
                seats.Values.Any(s=>s.Identity==identity))return Guid.Empty;
            Guid lease=Guid.NewGuid();
            seats.Add(lease,(identity,0));
            return lease;
        }
    }
    internal void Disconnect(Guid lease){
        lock(gate)seats.Remove(lease);
    }
    internal WatchState Guest(Guid lease,WatchCommand command){
        lock(gate){
            if(state.Closed)return state;
            if(!seats.TryGetValue(lease,out var seat)||command.Sequence<=seat.Sequence||
                command.PositionMs!=0||!Enum.IsDefined(command.Action))
                throw new InvalidDataException("无效的跟随请求");
            if(command.Action==WatchAction.Leave){
                seats.Remove(lease);
                return state with {Connected=false};
            }
            seats[lease]=(seat.Identity,command.Sequence);
            return state;
        }
    }
}
