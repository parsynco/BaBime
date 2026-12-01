using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Xunit.Abstractions;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// - S13:
/// ().
/// p95.
/// </summary>
public sealed class LoadSmokeTests(ITestOutputHelper output)
{
    [Fact]
    public async Task PublicEndpointsSurviveConcurrentBurst()
    {
        using var factory = new BabimehWebApplicationFactory();
        using var client = factory.CreateClient();

        const int requests = 60;
        const int concurrency = 10;
        string[] paths = ["/health", "/", "/admin/login"];
        var latencies = new ConcurrentBag<double>();
        var failures = new ConcurrentQueue<string>();

        await Parallel.ForEachAsync(
            Enumerable.Range(0, requests),
            new ParallelOptions { MaxDegreeOfParallelism = concurrency },
            async (index, cancellationToken) =>
            {
                var path = paths[index % paths.Length];
                var stopwatch = Stopwatch.StartNew();
                using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
                stopwatch.Stop();
                latencies.Add(stopwatch.Elapsed.TotalMilliseconds);

                if (!response.IsSuccessStatusCode)
                {
                    failures.Enqueue($"{path} -> {(int)response.StatusCode}");
                }
            });

        var ordered = latencies.OrderBy(value => value).ToArray();
        var p95 = ordered[(int)Math.Ceiling(ordered.Length * 0.95) - 1];
        var average = ordered.Average();
        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{requests} requests, concurrency {concurrency}: avg {average:F1} ms, p95 {p95:F1} ms, max {ordered[^1]:F1} ms"));

        Assert.Empty(failures);
        Assert.Equal(requests, ordered.Length);
        Assert.True(p95 < 5_000, $"p95 latency was {p95:F0} ms for a {concurrency}-way burst.");
    }
}
