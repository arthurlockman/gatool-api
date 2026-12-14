using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using GAToolAPI.Attributes;
using GAToolAPI.Helpers;
using GAToolAPI.Models;
using GAToolAPI.Services;
using Microsoft.AspNetCore.Mvc;
using NSwag.Annotations;
using StackExchange.Redis;

namespace GAToolAPI.Controllers;

[Route("ftc/v2/{year}")]
public class FtcApiController(
    FTCApiService ftcApi,
    FTCScoutApiService ftcScoutApi,
    TeamDataService teamDataService,
    IConnectionMultiplexer connectionMultiplexer,
    IConfiguration configuration)
    : ControllerBase
{
    private readonly IDatabase _redis = connectionMultiplexer.GetDatabase();

    /// <summary>
    ///     Gets FTC team list for a season, optionally filtered by event, state, or team number.
    /// </summary>
    /// <remarks>
    ///     To get all teams at a specific event, use GET /ftc/v2/2025/teams?eventCode=USMAWAL.
    ///     The event code is a query parameter, not a path segment. The year is the season's starting year
    ///     (for example, 2025 for the 2025-2026 season). All upstream pages are combined into one response.
    /// </remarks>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">Optional event code to filter teams.</param>
    /// <param name="state">Optional state/region to filter teams.</param>
    /// <param name="teamNumber">Optional team number to fetch a single team.</param>
    /// <returns>Team list (generic JSON).</returns>
    /// <response code="200">Returns the team list.</response>
    /// <response code="204">No teams found.</response>
    [HttpGet("teams")]
    [RedisCache("ftcapi:teams", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Team Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetTeams(string year, [FromQuery] string? eventCode,
        [FromQuery] string? state, [FromQuery] int? teamNumber)
    {
        var result = await teamDataService.GetFtcTeamData(year, eventCode, teamNumber, state);
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets the match schedule for an FTC event and tournament level.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="tournamentLevel">Tournament level (e.g. Qual, Playoff).</param>
    /// <returns>Schedule data as JSON.</returns>
    /// <response code="200">Returns the schedule.</response>
    /// <response code="204">No schedule found.</response>
    [HttpGet("schedule/{eventCode}/{tournamentLevel}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetEventSchedule(string year, string eventCode, string tournamentLevel)
    {
        var result = await ftcApi.GetGeneric($"{year}/schedule/{eventCode}?tournamentLevel={tournamentLevel}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets awards given at an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Awards list as JSON.</returns>
    /// <response code="200">Returns the event awards.</response>
    /// <response code="204">No awards found.</response>
    [HttpGet("awards/event/{eventCode}")]
    [RedisCache("ftcapi:awards", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetEventAwards(string year, string eventCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/awards/{eventCode}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets the list of FTC events for a season.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <returns>Event list as JSON.</returns>
    /// <response code="200">Returns the event list.</response>
    /// <response code="204">No events found.</response>
    [HttpGet("events")]
    [RedisCache("ftcapi:events", RedisCacheTime.OneHour)]
    [OpenApiTag("FTC Season Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetEvents(string year)
    {
        var result = await ftcApi.GetGeneric($"{year}/events");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets details for a single FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Event details as JSON.</returns>
    /// <response code="200">Returns the event details.</response>
    /// <response code="204">Event not found.</response>
    [HttpGet("events/{eventCode}")]
    [RedisCache("ftcapi:event", RedisCacheTime.OneHour)]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetEvent(string year, string eventCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/events?eventCode={eventCode}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets match scores for a range of matches at an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="tournamentLevel">Tournament level.</param>
    /// <param name="start">Start match number (or single match if start equals end).</param>
    /// <param name="end">End match number.</param>
    /// <returns>Score data as JSON.</returns>
    /// <response code="200">Returns the match scores.</response>
    /// <response code="204">No scores found.</response>
    [HttpGet("scores/{eventCode}/{tournamentLevel}/{start}/{end}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetScores(string year, string eventCode, string tournamentLevel, string start,
        string end)
    {
        JsonObject? result;
        if (start == end)
            result = await ftcApi.GetGeneric($"{year}/scores/{eventCode}/{tournamentLevel}?matchNumber={start}");
        else
            result = await ftcApi.GetGeneric($"{year}/scores/{eventCode}/{tournamentLevel}?start={start}&end={end}");

        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets all playoff match scores for an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Playoff scores as JSON.</returns>
    /// <response code="200">Returns the playoff scores.</response>
    /// <response code="204">No scores found.</response>
    [HttpGet("scores/{eventCode}/playoff")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetPlayoffScores(string year, string eventCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/scores/{eventCode}/Playoff");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets all qualification match scores for an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Qualification scores as JSON.</returns>
    /// <response code="200">Returns the qual scores.</response>
    /// <response code="204">No scores found.</response>
    [HttpGet("scores/{eventCode}/qual")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetQualScores(string year, string eventCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/scores/{eventCode}/Qual");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets the list of FTC leagues for a season.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <returns>League list as JSON.</returns>
    /// <response code="200">Returns the league list.</response>
    /// <response code="204">No leagues found.</response>
    [HttpGet("leagues")]
    [OpenApiTag("FTC League Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetLeagues(string year)
    {
        var result = await ftcApi.GetGeneric($"{year}/leagues");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets league rankings for an FTC region and league.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="regionCode">The region code.</param>
    /// <param name="leagueCode">The league code.</param>
    /// <returns>Rankings as JSON.</returns>
    /// <response code="200">Returns the league rankings.</response>
    /// <response code="204">No rankings found.</response>
    [HttpGet("leagues/rankings/{regionCode}/{leagueCode}")]
    [OpenApiTag("FTC League Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetLeagueRankings(string year, string regionCode, string leagueCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/leagues/rankings/{regionCode}/{leagueCode}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets match results for an FTC event and tournament level.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="tournamentLevel">Tournament level.</param>
    /// <returns>Match results as JSON.</returns>
    /// <response code="200">Returns the match results.</response>
    /// <response code="204">No matches found.</response>
    [HttpGet("matches/{eventCode}/{tournamentLevel}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetMatches(string year, string eventCode, string tournamentLevel)
    {
        var result = await ftcApi.GetGeneric($"{year}/matches/{eventCode}?tournamentLevel={tournamentLevel}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets hybrid schedule for an FTC event and tournament level.
    /// </summary>
    /// <remarks>Field assignments are matched by series and match number when absent from the hybrid data.</remarks>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <param name="tournamentLevel">Tournament level.</param>
    /// <returns>Hybrid schedule as JSON.</returns>
    /// <response code="200">Returns the hybrid schedule.</response>
    /// <response code="204">No schedule found.</response>
    [HttpGet("schedule/hybrid/{eventCode}/{tournamentLevel}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetHybridSchedule(string year, string eventCode, string tournamentLevel)
    {
        var result = await ftcApi.GetGeneric($"{year}/schedule/{eventCode}/{tournamentLevel}/hybrid");
        if (result == null) return NoContent();

        var hybrid = (JsonObject)result.DeepClone();
        if (GetProperty(hybrid, "schedule") is not JsonArray hybridMatches || hybridMatches.Count == 0)
            return Ok(hybrid);

        var schedule = await ftcApi.GetGeneric($"{year}/schedule/{eventCode}?tournamentLevel={tournamentLevel}");
        if (schedule == null || GetProperty(schedule, "schedule") is not JsonArray scheduleMatches)
            throw new InvalidOperationException("The FTC event schedule did not contain a schedule array.");

        var fields = scheduleMatches
            .Select(node => node as JsonObject
                ?? throw new InvalidOperationException("The FTC event schedule contains an invalid match."))
            .Where(match => GetProperty(match, "field") != null)
            .ToDictionary(
                match => GetMatchKey(match, "schedule"),
                match => GetProperty(match, "field")!);

        foreach (var node in hybridMatches)
        {
            var match = node as JsonObject
                ?? throw new InvalidOperationException("The FTC hybrid schedule contains an invalid match.");
            var key = GetMatchKey(match, "hybrid");
            if (GetProperty(match, "field") == null && fields.TryGetValue(key, out var field))
            {
                var fieldName = match.Select(property => property.Key)
                    .FirstOrDefault(name => string.Equals(name, "field", StringComparison.OrdinalIgnoreCase));
                match[fieldName ?? "field"] = field.DeepClone();
            }
        }

        return Ok(hybrid);
    }

    private static JsonNode? GetProperty(JsonObject obj, string name) =>
        obj.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static (int? Series, int MatchNumber) GetMatchKey(JsonObject match, string source) =>
        (GetProperty(match, "series")?.GetValue<int>(),
            GetProperty(match, "matchNumber")?.GetValue<int>()
                ?? throw new InvalidOperationException($"An FTC {source} match is missing its match number."));

    /// <summary>
    ///     Gets rankings for an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Rankings as JSON (wrapped in rankings property).</returns>
    /// <response code="200">Returns the event rankings.</response>
    /// <response code="204">No rankings found.</response>
    [HttpGet("rankings/{eventCode}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetRankings(string year, string eventCode)
    {
        var rankings = await ftcApi.GetGeneric($"{year}/rankings/{eventCode}");
        if (rankings == null) return NoContent();

        var result = new JsonObject
        {
            ["rankings"] = rankings
        };
        return Ok(result);
    }

    /// <summary>
    ///     Gets alliance selections for an FTC event.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The event code.</param>
    /// <returns>Alliance picks as JSON.</returns>
    /// <response code="200">Returns the alliance selections.</response>
    /// <response code="204">No alliances found.</response>
    [HttpGet("alliances/{eventCode}")]
    [OpenApiTag("FTC Event Data")]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetAlliances(string year, string eventCode)
    {
        var result = await ftcApi.GetGeneric($"{year}/alliances/{eventCode}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets awards for an FTC team for the current season and the two previous seasons.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="teamNumber">The FTC team number.</param>
    /// <returns>Dictionary of year to awards list.</returns>
    /// <response code="200">Returns awards for the last three seasons.</response>
    [HttpGet("team/{teamNumber:int}/awards")]
    [OpenApiTag("FTC Team Data")]
    [ProducesResponseType(typeof(Dictionary<string, TeamAwardsResponse?>), (int)HttpStatusCode.OK)]
    public async Task<IActionResult> GetTeamAwardsData(int year, int teamNumber)
    {
        var result = await GetLast3YearAwards(year, teamNumber);
        return Ok(result);
    }

    /// <summary>
    ///     Gets awards for multiple FTC teams for the current season and the two previous seasons.
    /// </summary>
    /// <param name="year">The competition year/season.</param>
    /// <param name="request">Request body containing list of team numbers.</param>
    /// <returns>Dictionary of team number to dictionary of year to awards.</returns>
    /// <response code="200">Returns awards for each requested team.</response>
    /// <response code="400">Teams list is empty.</response>
    [HttpPost("queryAwards")]
    [RedisCache("ftcapi:batch-team-awards", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Team Data")]
    [ProducesResponseType(typeof(Dictionary<int, Dictionary<string, TeamAwardsResponse?>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> QueryAwards(int year, [FromBody] TeamQueryRequest request)
    {
        if (request.Teams.Count == 0) return BadRequest("Teams list is required");

        var awards = await request.Teams.BatchToDictionaryAsync(
            team => GetLast3YearAwards(year, team),
            configuration.BatchMaxConcurrency(),
            HttpContext.RequestAborted);

        return Ok(awards);
    }

    /// <summary>
    ///     Gets quick statistics for a specific FTC team from FTC Scout
    /// </summary>
    /// <param name="year">The competition year/season</param>
    /// <param name="teamNumber">The FTC team number</param>
    /// <returns>Quick statistics data from FTC Scout API</returns>
    /// <response code="200">Returns the team's quick statistics</response>
    /// <response code="204">No data found for the specified team and year</response>
    [HttpGet("ftcscout/quick-stats/{teamNumber}")]
    [RedisCache("ftcscout:quick-stats", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Scout Team Data")]
    [ProducesResponseType(typeof(FtcScoutQuickStats), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetFtcScoutQuickStats(string year, string teamNumber)
    {
        var result = await ftcScoutApi.Get<FtcScoutQuickStats>($"teams/{teamNumber}/quick-stats?season={year}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets season quick statistics for all teams with stats at an FTC Scout event.
    /// </summary>
    /// <remarks>
    ///     Results are ordered by team number and contain season-best OPRs and rankings.
    /// </remarks>
    /// <param name="year">The competition year/season.</param>
    /// <param name="eventCode">The FTC Scout event code.</param>
    /// <returns>Quick statistics for teams at the event.</returns>
    /// <response code="200">Returns the teams' quick statistics.</response>
    /// <response code="204">No data found for the specified event and year.</response>
    [HttpGet("ftcscout/events/{eventCode}/quick-stats")]
    [RedisCache("ftcscout:event-quick-stats", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Scout Event Data")]
    [ProducesResponseType(typeof(List<FtcScoutQuickStats>), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetFtcScoutEventQuickStats(string year, string eventCode)
    {
        var result = await ftcScoutApi.Get<List<FtcScoutQuickStats>>($"events/{year}/{eventCode}/quick-stats");
        if (result == null) return NoContent();
        return Ok(result);
    }

    /// <summary>
    ///     Gets events data for a specific FTC team from FTC Scout
    /// </summary>
    /// <param name="year">The competition year/season</param>
    /// <param name="teamNumber">The FTC team number</param>
    /// <returns>Events data from FTC Scout API</returns>
    /// <response code="200">Returns the team's events data</response>
    /// <response code="204">No data found for the specified team and year</response>
    [HttpGet("ftcscout/events/{teamNumber}")]
    [RedisCache("ftcscout:events", RedisCacheTime.FiveMinutes)]
    [OpenApiTag("FTC Scout Team Data")]
    [ProducesResponseType(typeof(List<FtcScoutEventData>), (int)HttpStatusCode.OK)]
    [ProducesResponseType((int)HttpStatusCode.NoContent)]
    public async Task<IActionResult> GetFtcScoutEvents(string year, string teamNumber)
    {
        var result = await ftcScoutApi.Get<List<FtcScoutEventData>>($"teams/{teamNumber}/events/{year}");
        if (result == null) return NoContent();
        return Ok(result);
    }

    #region Private Methods

    private async Task<TeamAwardsResponse?> GetTeamAwards(int season, int team)
    {
        var cacheKey = $"ftc:team:{team}:season:{season}:awards";

        var cachedResult = await _redis.StringGetAsync(cacheKey);
        if (!string.IsNullOrEmpty(cachedResult))
            return JsonSerializer.Deserialize<TeamAwardsResponse?>(cachedResult.ToString());

        try
        {
            var result = await ftcApi.Get<TeamAwardsResponse>($"{season}/awards/{team}");
            var currentFtcSeason = FtcSeasonHelper.GetCurrentSeasonYear();
            var cachePeriod = season == currentFtcSeason ? TimeSpan.FromMinutes(5) : TimeSpan.FromDays(14);
            await _redis.StringSetAsync(cacheKey, JsonSerializer.Serialize(result), cachePeriod);
            return result;
        }
        catch
        {
            return null;
        }
    }

    private async Task<Dictionary<string, TeamAwardsResponse?>> GetLast3YearAwards(int year, int team)
    {
        var currentYearAwards = await GetTeamAwards(year, team);
        var pastYearAwards = await GetTeamAwards(year - 1, team);
        var secondYearAwards = await GetTeamAwards(year - 2, team);

        return new Dictionary<string, TeamAwardsResponse?>
        {
            [year.ToString()] = currentYearAwards,
            [(year - 1).ToString()] = pastYearAwards,
            [(year - 2).ToString()] = secondYearAwards
        };
    }

    #endregion
}