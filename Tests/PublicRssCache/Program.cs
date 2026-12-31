using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

var tests = new (string Name, Func<Task> Run)[]
{
    ("allowlist+precancel", AllowlistAndPreCancel),
    ("sync-success", SyncSuccess),
    ("discard-invalid-only", DiscardInvalidOnly),
    ("sync-throw", SyncThrow),
    ("failure-retry", FailureRetry),
    ("coalesce+cancel+reuse", CoalesceCancelReuse),
    ("fetch-outside-lock", FetchOutsideLock),
    ("expiry+eviction", ExpiryAndEviction),
    ("512KiB-limit", SizeLimit),
};
int failed = 0;
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
    }
}
Console.WriteLine(failed == 0 ? $"ALL PASS ({tests.Length}/{tests.Length})" : $"FAILED ({failed}/{tests.Length})");
return failed == 0 ? 0 : 1;

static string Rss(string query) => "https://nyaa.si/?page=rss&q=" + query + "&c=1_0&f=0";

static void Check(bool ok, string what)
{
    if (!ok) throw new Exception("assert failed: " + what);
}

static void Same(byte[] expected, byte[] actual)
{
    Check(expected.AsSpan().SequenceEqual(actual), "byte payload mismatch");
}

static async Task<T> Expect<T>(Task task) where T : Exception
{
    try
    {
        await task.WaitAsync(TimeSpan.FromSeconds(2));
    }
    catch (T ex)
    {
        return ex;
    }
    catch (Exception ex)
    {
        throw new Exception($"expected {typeof(T).Name}, got {ex.GetType().Name}", ex);
    }
    throw new Exception($"expected {typeof(T).Name}, got success");
}

static async Task AllowlistAndPreCancel()
{
    int fetches = 0;
    var cache = new PublicRssCache(_ =>
    {
        Interlocked.Increment(ref fetches);
        return Task.FromResult(new byte[] { 1 });
    }, () => 0);
    string[] rejected =
    {
        "not a url", "", "file:///nyaa.si/?page=rss",
        "http://127.0.0.1/?page=rss", "http://localhost/?page=rss", "http://[::1]/?page=rss",
        "https://192.168.1.20/?page=rss", "https://10.0.0.5/?page=rss",
        "https://example.com/?page=rss", "https://nyaa.si.evil.test/?page=rss",
        "https://evil.test/nyaa.si/?page=rss", "https://nyaa.si@evil.test/?page=rss",
        "https://user@nyaa.si/?page=rss", "https://nyaa.si:8443/?page=rss",
        "https://nyaa.si/?page=search", "https://nyaa.si/?page=RSS",
        "https://nyaa.si/rss?page=rss",
    };
    foreach (string url in rejected)
    {
        bool threw = false;
        try
        {
            _ = cache.Get(url, CancellationToken.None);
        }
        catch (ArgumentException)
        {
            threw = true;
        }
        Check(threw, "reject " + url);
    }
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    bool wasCanceled = false;
    try
    {
        _ = cache.Get(Rss("precancel"), canceled.Token);
    }
    catch (OperationCanceledException)
    {
        wasCanceled = true;
    }
    Check(wasCanceled && fetches == 0, "pre-canceled token must not fetch");
    string[] accepted =
    {
        Rss("one"), Rss("two"),
    };
    foreach(string bad in new[]{ "http://nyaa.si/?page=rss&q=http",
        "https://www.nyaa.si/?page=rss&q=www", "https://NYAA.SI/?q=case&page=rss",
    }) {try {await cache.Get(bad,CancellationToken.None);throw new Exception("bad url");} catch(ArgumentException){}}
    foreach (string url in accepted)
    {
        byte[] data = await cache.Get(url, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
        Check(data.Length == 1 && data[0] == 1, "accept " + url);
    }
    Check(fetches == accepted.Length, "every full url is a distinct cache key");
}

static async Task SyncSuccess()
{
    var clock = new FakeClock(1_000);
    int fetches = 0;
    byte[] payload = { 1, 2, 3, 4 };
    var cache = new PublicRssCache(_ =>
    {
        fetches++;
        return Task.FromResult(payload);
    }, () => clock.Now);
    Same(payload, await cache.Get(Rss("sync-ok"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 1, "one fetch");
    Task<byte[]> second = cache.Get(Rss("sync-ok"), CancellationToken.None);
    Check(second.IsCompletedSuccessfully, "sync success is cached before Get returns");
    Same(payload, second.Result);
    Check(fetches == 1, "second read is a hit");
    clock.Now += 59_999;
    Same(payload, await cache.Get(Rss("sync-ok"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 1, "hit at 59.999s");
    clock.Now += 1;
    Same(payload, await cache.Get(Rss("sync-ok"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 2, "expired at exactly 60s");
}

static async Task SyncThrow()
{
    int fetches = 0;
    bool fail = true;
    byte[] payload = { 9, 8, 7 };
    var cache = new PublicRssCache(_ =>
    {
        fetches++;
        if (fail) throw new InvalidOperationException("sync boom");
        return Task.FromResult(payload);
    }, () => 100);
    Task<byte[]> first = cache.Get(Rss("sync-throw"), CancellationToken.None);
    Check(first.IsFaulted, "sync throw becomes a faulted task");
    InvalidOperationException ex = await Expect<InvalidOperationException>(first);
    Check(ex.Message == "sync boom", "original exception preserved");
    Check(fetches == 1, "one failed fetch");
    fail = false;
    Same(payload, await cache.Get(Rss("sync-throw"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 2, "sync failure was not cached");
    Same(payload, await cache.Get(Rss("sync-throw"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 2, "retry success cached");
}

static async Task FailureRetry()
{
    int fetches = 0;
    byte[] payload = { 5, 5, 5 };
    var cache = new PublicRssCache(async _ =>
    {
        int call = Interlocked.Increment(ref fetches);
        await Task.Yield();
        if (call == 1) throw new IOException("offline failure");
        return payload;
    }, () => 200);
    IOException ex = await Expect<IOException>(cache.Get(Rss("retry"), CancellationToken.None));
    Check(ex.Message == "offline failure" && fetches == 1, "async failure propagated");
    Same(payload, await cache.Get(Rss("retry"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 2, "failed request retried");
    Same(payload, await cache.Get(Rss("retry"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 2, "successful retry cached");
}

static async Task CoalesceCancelReuse()
{
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    int fetches = 0;
    byte[] payload = { 4, 3, 2, 1 };
    var cache = new PublicRssCache(_ =>
    {
        Interlocked.Increment(ref fetches);
        entered.TrySetResult();
        return release.Task;
    }, () => 500);
    using var canceled = new CancellationTokenSource();
    Task<byte[]> a = cache.Get(Rss("merged"), canceled.Token);
    Task<byte[]> b = cache.Get(Rss("merged"), CancellationToken.None);
    Task<byte[]> c = cache.Get(Rss("merged"), CancellationToken.None);
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    Check(fetches == 1 && !a.IsCompleted && !b.IsCompleted && !c.IsCompleted, "cold requests merged");
    canceled.Cancel();
    await Expect<OperationCanceledException>(a);
    Check(fetches == 1 && !release.Task.IsCompleted, "waiter cancellation does not cancel shared fetch");
    release.SetResult(payload);
    Same(payload, await b.WaitAsync(TimeSpan.FromSeconds(2)));
    Same(payload, await c.WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 1, "remaining waiters share one fetch");
    Same(payload, await cache.Get(Rss("merged"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 1, "later call reuses completed shared fetch");
}

static async Task FetchOutsideLock()
{
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    byte[] slowData = { 1, 1 };
    byte[] fastData = { 2, 2 };
    var cache = new PublicRssCache(url =>
    {
        if (url == Rss("slow"))
        {
            entered.TrySetResult();
            return release.Task;
        }
        return Task.FromResult(fastData);
    }, () => 0);
    Task<byte[]> slow = cache.Get(Rss("slow"), CancellationToken.None);
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    try
    {
        Task<byte[]> fast = Task.Run(() => cache.Get(Rss("fast"), CancellationToken.None));
        Task winner = await Task.WhenAny(fast, Task.Delay(TimeSpan.FromSeconds(2)));
        Check(winner == fast, "cache waited for fetch while holding its lock");
        Same(fastData, await fast.WaitAsync(TimeSpan.FromSeconds(2)));
    }
    finally
    {
        release.TrySetResult(slowData);
    }
    Same(slowData, await slow.WaitAsync(TimeSpan.FromSeconds(2)));
}

static async Task ExpiryAndEviction()
{
    var clock = new FakeClock(1_000);
    var counts = new Dictionary<string, int>(StringComparer.Ordinal);
    var cache = new PublicRssCache(url =>
    {
        counts[url] = counts.GetValueOrDefault(url) + 1;
        return Task.FromResult(new[] { (byte)counts[url] });
    }, () => clock.Now);
    async Task<byte[]> Fetch(string url) =>
        await cache.Get(url, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
    string[] urls = Enumerable.Range(0, 17).Select(i => Rss("evict" + i)).ToArray();
    for (int i = 0; i < 16; i++)
    {
        byte[] first = await Fetch(urls[i]);
        Check(first[0] == 1, "initial fetch " + i);
        clock.Now += 10;
    }
    byte[] newest = await Fetch(urls[16]);
    Check(newest[0] == 1, "17th url fetched");
    byte[] oldest = await Fetch(urls[0]);
    Check(oldest[0] == 2 && counts[urls[0]] == 2, "oldest entry evicted at capacity 16");
    byte[] early = await Fetch(urls[1]);
    Check(early[0] == 2 && counts[urls[1]] == 2, "second oldest evicted next");
    Check(counts[urls[16]] == 1, "newest entry retained");
    clock.Now = 61_152;
    byte[] expired = await Fetch(urls[3]);
    Check(expired[0] == 2 && counts[urls[3]] == 2, "expired entry refetched");
    Check(counts[urls[16]] == 1, "unexpired entry still cached");
    clock.Now = 61_160;
    byte[] boundary = await Fetch(urls[16]);
    Check(boundary[0] == 2 && counts[urls[16]] == 2, "entry expires at its 60s boundary");
}

static async Task SizeLimit()
{
    byte[] exact = new byte[512 * 1024];
    exact[0] = 7;
    exact[^1] = 9;
    byte[] current = exact;
    int fetches = 0;
    var cache = new PublicRssCache(_ =>
    {
        fetches++;
        return Task.FromResult(current);
    }, () => 0);
    byte[] got = await cache.Get(Rss("exact"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
    Check(got.Length == exact.Length && got[0] == 7 && got[^1] == 9, "exactly 512 KiB accepted");
    await cache.Get(Rss("exact"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
    Check(fetches == 1, "exactly 512 KiB cached");
    current = new byte[512 * 1024 + 1];
    Same(current, await cache.Get(Rss("oversize"), CancellationToken.None));
    Check(fetches == 2, "oversize passed through");
    Same(current, await cache.Get(Rss("oversize"), CancellationToken.None));
    Check(fetches == 3, "oversize not cached");
    current = new byte[] { 1, 2, 3 };
    Same(current, await cache.Get(Rss("oversize"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    Check(fetches == 4, "oversize failure retried successfully");
}

static async Task DiscardInvalidOnly()
{
    int calls = 0;
    var cache = new PublicRssCache(_ => Task.FromResult(new byte[]{(byte)++calls}), () => 0);
    var url = Rss("OVA");
    var invalid = await cache.Get(url, default);
    cache.Discard(url, invalid);
    var valid = await cache.Get(url, default);
    cache.Discard(url, invalid);
    Same(valid, await cache.Get(url, default));
    Check(calls == 2 && valid[0] == 2, "late discard must preserve replacement");
}

sealed class FakeClock
{
    public long Now;
    public FakeClock(long now) => Now = now;
}
