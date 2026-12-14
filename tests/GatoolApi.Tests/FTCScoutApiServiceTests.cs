using System.Net;
using System.Text;
using GAToolAPI.Services;
using Microsoft.Extensions.DependencyInjection;
using ZiggyCreatures.Caching.Fusion;

namespace GatoolApi.Tests;

public class FTCScoutApiServiceTests
{
    [Fact]
    public async Task GetGeneric_CachesNotFoundAsNull()
    {
        var handler = new SequenceHttpMessageHandler(
            (HttpStatusCode.NotFound, "{}"));
        using var httpClient = new HttpClient(handler);
        var cache = CreateCache();
        var ttl = new CacheTtlContext { Duration = TimeSpan.FromMinutes(5) };
        var service = new FTCScoutApiService(httpClient, cache, ttl);

        var first = await service.GetGeneric("teams/1/quick-stats?season=2026");
        var second = await service.GetGeneric("teams/1/quick-stats?season=2026");

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task GetTyped_CachesNotFoundAsNull()
    {
        var handler = new SequenceHttpMessageHandler(
            (HttpStatusCode.NotFound, "{}"));
        using var httpClient = new HttpClient(handler);
        var cache = CreateCache();
        var ttl = new CacheTtlContext { Duration = TimeSpan.FromMinutes(5) };
        var service = new FTCScoutApiService(httpClient, cache, ttl);

        var first = await service.Get<TestPayload>("teams/1/quick-stats?season=2026");
        var second = await service.Get<TestPayload>("teams/1/quick-stats?season=2026");

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task GetTyped_ReturnsStaleDataAfterUpstreamFailure()
    {
        var handler = new SequenceHttpMessageHandler(
            (HttpStatusCode.OK, """{"name":"fresh"}"""),
            (HttpStatusCode.TooManyRequests, "rate limited"));
        using var httpClient = new HttpClient(handler);
        var cache = CreateCache();
        var ttl = new CacheTtlContext { Duration = TimeSpan.FromMilliseconds(50) };
        var service = new FTCScoutApiService(httpClient, cache, ttl);

        var initial = await service.Get<TestPayload>("teams/1/quick-stats?season=2026");
        await Task.Delay(100);

        var stale = await service.Get<TestPayload>("teams/1/quick-stats?season=2026");
        var throttled = await service.Get<TestPayload>("teams/1/quick-stats?season=2026");

        Assert.Equal("fresh", initial?.Name);
        Assert.Equal("fresh", stale?.Name);
        Assert.Equal("fresh", throttled?.Name);
        Assert.Equal(2, handler.RequestCount);
    }

    private static IFusionCache CreateCache()
    {
        var services = new ServiceCollection();
        services.AddFusionCache();
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IFusionCache>();
    }

    public sealed class TestPayload
    {
        public string? Name { get; set; }
    }

    private sealed class SequenceHttpMessageHandler(params (HttpStatusCode Status, string Body)[] responses)
        : HttpMessageHandler
    {
        private int _requestCount;

        public int RequestCount => _requestCount;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var index = Interlocked.Increment(ref _requestCount) - 1;
            var response = responses[Math.Min(index, responses.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(response.Status)
            {
                Content = new StringContent(response.Body, Encoding.UTF8, "application/json")
            });
        }
    }
}
