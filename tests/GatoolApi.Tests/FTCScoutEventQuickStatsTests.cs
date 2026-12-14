using System.Net;
using System.Reflection;
using GAToolAPI.Controllers;
using GAToolAPI.Exceptions;
using GAToolAPI.Models;
using GAToolAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion;

namespace GatoolApi.Tests;

public class FTCScoutEventQuickStatsTests
{
    [Fact]
    public async Task GetEventQuickStats_ReturnsTeamsInUpstreamOrder()
    {
        using var handler = new StubHandler(HttpStatusCode.OK,
            """[{"season":2025,"number":123,"tot":{"value":42.5,"rank":2},"auto":{"value":12.5,"rank":3},"dc":{"value":30,"rank":4},"eg":{"value":5,"rank":6},"count":20},{"season":2025,"number":456}]""");
        using var httpClient = new HttpClient(handler);
        using var provider = CreateProvider();
        var controller = CreateController(httpClient, provider);

        var result = await controller.GetFtcScoutEventQuickStats("2025", "USORPOS");

        Assert.Equal("https://api.ftcscout.org/rest/v1/events/2025/USORPOS/quick-stats", handler.RequestUri);
        var ok = Assert.IsType<OkObjectResult>(result);
        var teams = Assert.IsType<List<FtcScoutQuickStats>>(ok.Value);
        Assert.Equal(new int?[] { 123, 456 }, teams.Select(team => team.Number));
        Assert.Equal(2025, teams[0].Season);
        Assert.Equal(42.5, teams[0].Tot?.Value);
        Assert.Equal(2, teams[0].Tot?.Rank);
        Assert.Equal(12.5, teams[0].Auto?.Value);
        Assert.Equal(3, teams[0].Auto?.Rank);
        Assert.Equal(30, teams[0].Dc?.Value);
        Assert.Equal(4, teams[0].Dc?.Rank);
        Assert.Equal(5, teams[0].Eg?.Value);
        Assert.Equal(6, teams[0].Eg?.Rank);
        Assert.Equal(20, teams[0].Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]", true)]
    [InlineData(HttpStatusCode.NotFound, "{}", false)]
    public async Task GetEventQuickStats_HandlesEmptyAndMissingResults(HttpStatusCode status, string body, bool isEmpty)
    {
        using var handler = new StubHandler(status, body);
        using var httpClient = new HttpClient(handler);
        using var provider = CreateProvider();
        var controller = CreateController(httpClient, provider);

        var result = await controller.GetFtcScoutEventQuickStats("2025", "USORPOS");

        if (isEmpty)
            Assert.Empty(Assert.IsType<List<FtcScoutQuickStats>>(Assert.IsType<OkObjectResult>(result).Value));
        else
            Assert.IsType<NoContentResult>(result);
    }

    [Fact]
    public async Task GetEventQuickStats_PropagatesUpstreamErrors()
    {
        using var handler = new StubHandler(HttpStatusCode.TooManyRequests, "rate limited");
        using var httpClient = new HttpClient(handler);
        using var provider = CreateProvider();
        var controller = CreateController(httpClient, provider);

        await Assert.ThrowsAsync<ExternalApiException>(() =>
            controller.GetFtcScoutEventQuickStats("2025", "USORPOS"));
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddFusionCache();
        return services.BuildServiceProvider();
    }

    private static FtcApiController CreateController(HttpClient client, ServiceProvider provider)
    {
        var service = new FTCScoutApiService(client, provider.GetRequiredService<IFusionCache>(),
            new CacheTtlContext());
        var redis = DispatchProxy.Create<IConnectionMultiplexer, RedisStub>();
        return new FtcApiController(null!, service, null!, redis, null!);
    }

    public class RedisStub : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IConnectionMultiplexer.GetDatabase)
                ? null
                : throw new NotSupportedException($"Unexpected Redis call: {targetMethod?.Name}");
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri?.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
