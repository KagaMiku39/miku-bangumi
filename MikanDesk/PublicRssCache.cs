using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

public sealed class PublicRssCache
{
    const int TtlMs = 60_000, MaxEntries = 16, MaxBytes = 512 * 1024;
    readonly object gate = new();
    readonly Func<string, Task<byte[]>> fetch;
    readonly Func<long> clock;
    readonly Dictionary<string, (byte[] Data, long Until)> cache = new(StringComparer.Ordinal);
    readonly Dictionary<string, TaskCompletionSource<byte[]>> pending = new(StringComparer.Ordinal);
    public PublicRssCache(Func<string, Task<byte[]>> fetch, Func<long> clock) => (this.fetch, this.clock) = (fetch, clock);
    // Keep a bounded URL index independent of result expiry. Two titles can
    // share a translated query and each may explicitly refresh it later.
    readonly Dictionary<string,HashSet<string>> owners=new(StringComparer.Ordinal);
    readonly LinkedList<string> recentUrls=new();
    public Task<byte[]> Get(string url, CancellationToken ct)=>Get(url,ct,null);
    internal Task<byte[]> Get(string url, CancellationToken ct,string? title)
    {
        ct.ThrowIfCancellationRequested();
        if (!Allowed(url)) throw new ArgumentException("Only public NYAA RSS URLs are allowed.", nameof(url));
        TaskCompletionSource<byte[]> shared;
        bool start = false;
        lock (gate)
        {
            long now = clock();
            if(title!=null){
                if(!owners.TryGetValue(url,out var ids)){
                    if(owners.Count>=MaxEntries){
                        owners.Remove(recentUrls.First!.Value);
                        recentUrls.RemoveFirst();
                    }
                    owners[url]=ids=new();
                }else recentUrls.Remove(url);
                recentUrls.AddLast(url);
                ids.Add(title);
            }
            if (cache.TryGetValue(url, out var hit) && hit.Until > now) return Task.FromResult(hit.Data);
            cache.Remove(url);
            if (!pending.TryGetValue(url, out shared!))
            {
                shared = new(TaskCreationOptions.RunContinuationsAsynchronously);
                pending[url] = shared;
                start = true;
            }
        }
        if (start) _ = Load(url, shared);
        return shared.Task.WaitAsync(ct);
    }
    internal void ExpireTitle(string title){
        lock(gate){
            foreach(var pair in owners)if(pair.Value.Contains(title))cache.Remove(pair.Key);
        }
    }
    internal void Expire(string url)
    {
        lock (gate) cache.Remove(url);
    }
    internal void Discard(string url, byte[] invalid)
    {
        lock (gate)
            if (cache.TryGetValue(url, out var hit) && ReferenceEquals(hit.Data, invalid)) cache.Remove(url);
    }
    async Task Load(string url, TaskCompletionSource<byte[]> shared)
    {
        try
        {
            byte[] data = await fetch(url).ConfigureAwait(false);
            if (data == null) throw new InvalidOperationException("Invalid RSS payload.");
            lock (gate)
            {
                long now = clock();
                foreach (string key in cache.Where(x => x.Value.Until <= now).Select(x => x.Key).ToArray()) cache.Remove(key);
                if (data.Length is > 0 and <= MaxBytes) cache[url] = (data, now + TtlMs);
                while (cache.Count > MaxEntries) cache.Remove(cache.MinBy(x => x.Value.Until).Key);
                pending.Remove(url);
            }
            shared.TrySetResult(data);
        }
        catch (Exception ex)
        {
            lock (gate) pending.Remove(url);
            shared.TrySetException(ex);
            _ = shared.Task.Exception;
        }
    }
    static bool Allowed(string url) =>
        url.StartsWith("https://nyaa.si/?page=rss&q=",StringComparison.Ordinal) &&
        url.EndsWith("&c=1_0&f=0",StringComparison.Ordinal) &&
        url.Count(c=>c=='&')==3 && !url.Contains('#');
}
