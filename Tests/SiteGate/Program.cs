using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

await Scenarios.RunAsync();

static class Scenarios
{
    public static async Task RunAsync()
    {
        await RetryAfter429Async();
        await Forbidden403Async();
        await Unavailable503Async();
        await PathSpacingAsync();
        await SharedAcrossHttpClientsAsync();
        await IndependentDomainsAsync();
        await SameSiteConcurrencyAsync();
        await CancellationRecoveryAsync();
        Console.WriteLine("ALL CHECKS PASSED");
    }

    static HttpResponseMessage Reply(HttpRequestMessage request, HttpStatusCode status) =>
        new(status) { RequestMessage = request };

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("CHECK FAILED: " + message);
    }

    static string F(double value) => value.ToString("0", CultureInfo.InvariantCulture);

    static double Ms(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    static HttpStatusCode? GetStatus(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
            if (current is HttpRequestException http && http.StatusCode.HasValue)
                return http.StatusCode.Value;
        return null;
    }

    static async Task<double> RejectedAsync(HttpClient client, string url)
    {
        Stopwatch sw = Stopwatch.StartNew();
        try
        {
            using HttpResponseMessage unexpected = await client.GetAsync(url);
            throw new InvalidOperationException($"expected HttpRequestException(429), got {(int)unexpected.StatusCode}");
        }
        catch (HttpRequestException ex) when (GetStatus(ex) == HttpStatusCode.TooManyRequests)
        {
            return sw.Elapsed.TotalMilliseconds;
        }
    }

    static async Task RetryAfter429Async()
    {
        Console.WriteLine("== 429 + Retry-After ==");
        using var handler = new MemoryHandler((request, _) =>
        {
            HttpResponseMessage response = Reply(request, (HttpStatusCode)429);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return Task.FromResult(response);
        });
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(10) };

        Stopwatch sw = Stopwatch.StartNew();
        using (HttpResponseMessage first = await client.GetAsync("http://retry429.test/path-a"))
        {
            Console.WriteLine($"first status={(int)first.StatusCode} Retry-After={first.Headers.RetryAfter?.Delta?.TotalSeconds}s calls={handler.Calls} elapsed={F(sw.Elapsed.TotalMilliseconds)}ms");
            Check(first.StatusCode == (HttpStatusCode)429, "first response should be 429");
        }

        double rejected = await RejectedAsync(client, "http://retry429.test/path-b");
        Check(rejected < 250, $"blocked request should fail fast, got {F(rejected)}ms");
        Check(handler.Calls == 1, "blocked request must not reach memory handler");
        Console.WriteLine($"second rejected=HttpRequestException(429) elapsed={F(rejected)}ms calls={handler.Calls} (blocked >=300s fallback; Retry-After=1s)");
    }

    static async Task Forbidden403Async()
    {
        Console.WriteLine("== 403 ==");
        using var handler = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.Forbidden)));
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(10) };

        Stopwatch sw = Stopwatch.StartNew();
        using (HttpResponseMessage first = await client.GetAsync("http://forbidden403.test/path-a"))
        {
            Console.WriteLine($"first status={(int)first.StatusCode} calls={handler.Calls} elapsed={F(sw.Elapsed.TotalMilliseconds)}ms");
            Check(first.StatusCode == HttpStatusCode.Forbidden, "first response should be 403");
        }

        double rejected = await RejectedAsync(client, "http://forbidden403.test/path-b");
        Check(rejected < 250, $"blocked request should fail fast, got {F(rejected)}ms");
        Check(handler.Calls == 1, "blocked request must not reach memory handler");
        Console.WriteLine($"second rejected=HttpRequestException(429) elapsed={F(rejected)}ms calls={handler.Calls} (blocked >=1800s fallback)");
    }

    static async Task Unavailable503Async()
    {
        Console.WriteLine("== 503 ==");
        using var handler = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.ServiceUnavailable)));
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(10) };

        Stopwatch sw = Stopwatch.StartNew();
        using (HttpResponseMessage first = await client.GetAsync("http://unavailable503.test/path-a"))
        {
            Console.WriteLine($"first status={(int)first.StatusCode} calls={handler.Calls} elapsed={F(sw.Elapsed.TotalMilliseconds)}ms");
            Check(first.StatusCode == HttpStatusCode.ServiceUnavailable, "first response should be 503");
        }

        double rejected = await RejectedAsync(client, "http://unavailable503.test/path-b");
        Check(rejected < 250, $"blocked request should fail fast, got {F(rejected)}ms");
        Check(handler.Calls == 1, "blocked request must not reach memory handler");
        Console.WriteLine($"second rejected=HttpRequestException(429) elapsed={F(rejected)}ms calls={handler.Calls} (blocked >=30s fallback)");
    }

    static async Task PathSpacingAsync()
    {
        Console.WriteLine("== Different paths (same-host spacing) ==");
        await OnePathSpacingAsync("paths-normal.test", ["/show/a", "/show/b"], 900);
        await OnePathSpacingAsync("paths-torrent.test", ["/dl/a.torrent", "/dl/b.torrent"], 600);
    }

    static async Task OnePathSpacingAsync(string host, string[] paths, int expectedGap)
    {
        using var handler = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.OK)));
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(10) };

        foreach (string path in paths)
        {
            using HttpResponseMessage response = await client.GetAsync($"http://{host}{path}");
            Check(response.StatusCode == HttpStatusCode.OK, $"{path} should succeed");
        }

        IReadOnlyList<HandlerCall> log = handler.Log;
        Check(log.Count == paths.Length, "handler call count mismatch");
        double[] starts = log.Select(call => Ms(log[0].Timestamp, call.Timestamp)).ToArray();
        double gap = Ms(log[0].Timestamp, log[1].Timestamp);
        Check(gap >= expectedGap - 120, $"{host} gap {F(gap)}ms below {expectedGap}ms");
        Check(gap <= expectedGap + 1500, $"{host} gap {F(gap)}ms unexpectedly large");
        Console.WriteLine($"host={host} paths=[{string.Join(",", paths)}] calls={handler.Calls} starts=[{string.Join(",", starts.Select(F))}]ms gap={F(gap)}ms expected>={expectedGap}ms");
    }

    static async Task SharedAcrossHttpClientsAsync()
    {
        Console.WriteLine("== Same host across two HttpClient/SiteGate instances ==");
        using var handler1 = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.OK)));
        using var handler2 = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.OK)));
        using var client1 = new HttpClient(new SiteGate(handler1)) { Timeout = TimeSpan.FromSeconds(10) };
        using var client2 = new HttpClient(new SiteGate(handler2)) { Timeout = TimeSpan.FromSeconds(10) };

        Stopwatch sw1 = Stopwatch.StartNew();
        using (HttpResponseMessage first = await client1.GetAsync("http://shared-clients.test/one"))
            Check(first.StatusCode == HttpStatusCode.OK, "client1 request should succeed");
        double firstMs = sw1.Elapsed.TotalMilliseconds;

        Stopwatch sw2 = Stopwatch.StartNew();
        using (HttpResponseMessage second = await client2.GetAsync("http://shared-clients.test/two"))
            Check(second.StatusCode == HttpStatusCode.OK, "client2 request should succeed");
        double secondMs = sw2.Elapsed.TotalMilliseconds;

        double gap = Ms(handler1.Log[0].Timestamp, handler2.Log[0].Timestamp);
        Check(handler1.Calls == 1 && handler2.Calls == 1, "each inner handler should be called once");
        Check(gap >= 780, $"cross-client handler gap {F(gap)}ms too small");
        Console.WriteLine($"client1 calls={handler1.Calls} elapsed={F(firstMs)}ms; client2 calls={handler2.Calls} elapsed={F(secondMs)}ms; handler-start gap={F(gap)}ms");
    }

    static async Task IndependentDomainsAsync()
    {
        Console.WriteLine("== Different domains concurrent ==");
        using var handler = new MemoryHandler(async (request, ct) =>
        {
            await Task.Delay(150, ct).ConfigureAwait(false);
            return Reply(request, HttpStatusCode.OK);
        });
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(10) };

        Stopwatch sw = Stopwatch.StartNew();
        Task<HttpResponseMessage> taskA = client.GetAsync("http://domain-a.test/a");
        Task<HttpResponseMessage> taskB = client.GetAsync("http://domain-b.test/b");
        using (HttpResponseMessage responseA = await taskA)
            Check(responseA.StatusCode == HttpStatusCode.OK, "domain-a should succeed");
        using (HttpResponseMessage responseB = await taskB)
            Check(responseB.StatusCode == HttpStatusCode.OK, "domain-b should succeed");
        double total = sw.Elapsed.TotalMilliseconds;

        IReadOnlyList<HandlerCall> log = handler.Log;
        Check(log.Count == 2, "two domain requests should reach handler");
        Check(log.Any(call => call.Host == "domain-a.test") && log.Any(call => call.Host == "domain-b.test"), "both domains should be logged");
        Check(handler.MaxInFlight == 2, $"different domains should overlap, max={handler.MaxInFlight}");
        double gap = Ms(log[0].Timestamp, log[1].Timestamp);
        Check(gap < 200, $"different-domain handler-start gap {F(gap)}ms too large");
        Console.WriteLine($"calls={handler.Calls} hosts=[{string.Join(",", log.Select(call => call.Host))}] maxInFlight={handler.MaxInFlight} handler-start gap={F(gap)}ms total={F(total)}ms");
    }

    static async Task SameSiteConcurrencyAsync()
    {
        Console.WriteLine("== Same-site concurrency (3 requests, slots=2) ==");
        using var handler = new MemoryHandler(async (request, ct) =>
        {
            await Task.Delay(1500, ct).ConfigureAwait(false);
            return Reply(request, HttpStatusCode.OK);
        });
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(30) };

        Stopwatch sw = Stopwatch.StartNew();
        Task<HttpResponseMessage>[] tasks = Enumerable.Range(1, 3)
            .Select(i => client.GetAsync($"http://concurrency.test/item/{i}"))
            .ToArray();
        HttpResponseMessage[] responses = await Task.WhenAll(tasks);
        foreach (HttpResponseMessage response in responses)
        {
            Check(response.StatusCode == HttpStatusCode.OK, "concurrent request should succeed");
            response.Dispose();
        }
        double total = sw.Elapsed.TotalMilliseconds;

        IReadOnlyList<HandlerCall> log = handler.Log;
        Check(log.Count == 3, "three requests should reach handler");
        Check(handler.MaxInFlight <= 2, $"slot limit exceeded: maxInFlight={handler.MaxInFlight}");
        double[] starts = log.Select(call => Ms(log[0].Timestamp, call.Timestamp)).ToArray();
        double[] gaps = starts.Skip(1).Select((value, index) => value - starts[index]).ToArray();
        Check(starts[1] >= 780, $"second start gap {F(starts[1])}ms too small");
        Check(starts[2] >= 1650, $"third start {F(starts[2])}ms too early");
        Console.WriteLine($"calls={handler.Calls} maxInFlight={handler.MaxInFlight} starts=[{string.Join(",", starts.Select(F))}]ms gaps=[{string.Join(",", gaps.Select(F))}]ms total={F(total)}ms");
    }

    static async Task CancellationRecoveryAsync()
    {
        Console.WriteLine("== Cancellation and recovery ==");
        using var handler = new MemoryHandler((request, _) =>
            Task.FromResult(Reply(request, HttpStatusCode.OK)));
        using var client = new HttpClient(new SiteGate(handler)) { Timeout = TimeSpan.FromSeconds(30) };

        Stopwatch sw = Stopwatch.StartNew();
        using (HttpResponseMessage first = await client.GetAsync("http://cancel.test/one"))
            Check(first.StatusCode == HttpStatusCode.OK, "first request should succeed");

        using var cts = new CancellationTokenSource();
        Task<HttpResponseMessage> second = client.GetAsync("http://cancel.test/two", cts.Token);
        await Task.Delay(150);
        cts.Cancel();
        bool canceled = false;
        try
        {
            using HttpResponseMessage ignored = await second;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        double cancelAt = sw.Elapsed.TotalMilliseconds;
        Check(canceled, "second request should be canceled");
        Check(handler.Calls == 1, "canceled request must not reach handler");

        Stopwatch sw3 = Stopwatch.StartNew();
        using (HttpResponseMessage third = await client.GetAsync("http://cancel.test/three"))
            Check(third.StatusCode == HttpStatusCode.OK, "recovery request should succeed");
        double recoveryWait = sw3.Elapsed.TotalMilliseconds;

        IReadOnlyList<HandlerCall> log = handler.Log;
        Check(handler.Calls == 2, "only first and recovery requests should reach handler");
        double gap = Ms(log[0].Timestamp, log[1].Timestamp);
        Check(gap >= 780, $"handler gap after recovery {F(gap)}ms too small");
        Console.WriteLine($"cancel elapsed={F(cancelAt)}ms canceled={canceled} callsAfterCancel=1; recovery wait={F(recoveryWait)}ms handlerCalls={handler.Calls} handler-start gap={F(gap)}ms");
    }
}

sealed class MemoryHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder;
    private readonly object logGate = new();
    private readonly List<HandlerCall> log = new();
    private int calls;
    private int inFlight;
    private int maxInFlightValue;

    public MemoryHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) =>
        this.responder = responder;

    public int Calls => Volatile.Read(ref calls);
    public int MaxInFlight => Volatile.Read(ref maxInFlightValue);

    public IReadOnlyList<HandlerCall> Log
    {
        get
        {
            lock (logGate) return log.ToArray();
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        long timestamp = Stopwatch.GetTimestamp();
        Uri uri = request.RequestUri!;
        Interlocked.Increment(ref calls);
        lock (logGate) log.Add(new HandlerCall(uri.Host, uri.AbsolutePath, timestamp));

        int active = Interlocked.Increment(ref inFlight);
        int observed;
        while (active > (observed = Volatile.Read(ref maxInFlightValue)))
            if (Interlocked.CompareExchange(ref maxInFlightValue, active, observed) == observed)
                break;

        try
        {
            return await responder(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref inFlight);
        }
    }
}

sealed record HandlerCall(string Host, string Path, long Timestamp);
