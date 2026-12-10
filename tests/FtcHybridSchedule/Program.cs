using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using GAToolAPI.Controllers;
using GAToolAPI.Services;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion;

var handler = new FakeHandler(
    """
    {"schedule":[
      {"series":2,"matchNumber":1,"scoreRedFinal":42},
      {"series":1,"matchNumber":1},
      {"series":2,"matchNumber":2,"field":"Existing"},
      {"series":3,"matchNumber":1},
      {"matchNumber":4}
    ]}
    """,
    """
    {"schedule":[
      {"series":1,"matchNumber":1,"field":"Field 1"},
      {"series":2,"matchNumber":1,"field":"Field 2"},
      {"series":2,"matchNumber":2,"field":"Other"},
      {"matchNumber":4,"field":"Qualification field"}
    ]}
    """);
var api = new FTCApiService(new HttpClient(handler), new FakeSecrets(),
    DispatchProxy.Create<IFusionCache, FakeProxy>(), new CacheTtlContext());
var controller = new FtcApiController(api, null!, null!,
    DispatchProxy.Create<IConnectionMultiplexer, FakeProxy>(), null!);

var response = (OkObjectResult)await controller.GetHybridSchedule("2025", "EVENT", "playoff");
var matches = ((JsonObject)response.Value!)["schedule"]!.AsArray();
Check(matches[0]!["field"]!.GetValue<string>() == "Field 2", "second series field");
Check(matches[1]!["field"]!.GetValue<string>() == "Field 1", "first series field");
Check(matches[2]!["field"]!.GetValue<string>() == "Existing", "existing field");
Check(matches[3]!["field"] == null, "unmatched series");
Check(matches[4]!["field"]!.GetValue<string>() == "Qualification field", "missing series");
Check(matches[0]!["scoreRedFinal"]!.GetValue<int>() == 42, "existing match data");
Console.WriteLine("FTC hybrid schedule checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException($"Failed: {description}");
}

public class FakeProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        method!.ReturnType == typeof(IDatabase) ? DispatchProxy.Create<IDatabase, FakeProxy>() : null;
}

public class FakeSecrets : ISecretProvider
{
    public string GetSecret(string name) => "test";
    public Task<string> GetSecretAsync(string name, CancellationToken cancellationToken = default) =>
        Task.FromResult("test");
}

public class FakeHandler(string hybrid, string schedule) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var json = request.RequestUri!.AbsolutePath.EndsWith("/hybrid", StringComparison.Ordinal)
            ? hybrid
            : schedule;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}
