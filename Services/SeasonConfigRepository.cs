using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using GAToolAPI.Models;

namespace GAToolAPI.Services;

/// <summary>
///     Reads and writes system configuration values from the <c>gatool-config</c> DynamoDB
///     table. Currently owns the current FRC / FTC season values, which were previously
///     stored in Secrets Manager as <c>FRCCurrentSeason</c> / <c>FTCCurrentSeason</c>.
/// </summary>
public class SeasonConfigRepository(
    IAmazonDynamoDB dynamoDbClient,
    IConfiguration configuration,
    ILogger<SeasonConfigRepository> logger)
{
    private const string ConfigKey = "seasons";
    private const string FrcAttributeName = "FRC";
    private const string FtcAttributeName = "FTC";

    private readonly string _tableName =
        configuration["DynamoDB:ConfigTable"] ?? "gatool-config";

    /// <summary>Gets the current season years for FRC and FTC, with the last update metadata.</summary>
    public async Task<SeasonConfig> GetCurrentSeasonsAsync(CancellationToken cancellationToken = default)
    {
        var (frc, ftc, updatedBy, updatedAt) = await LoadConfigItemAsync(cancellationToken);
        return new SeasonConfig(frc, ftc, updatedBy, updatedAt);
    }

    /// <summary>Gets the current FRC season year.</summary>
    public async Task<int> GetCurrentFrcSeasonAsync(CancellationToken cancellationToken = default)
    {
        var (frc, _, _, _) = await LoadConfigItemAsync(cancellationToken);
        return frc;
    }

    /// <summary>Gets the current FTC season year.</summary>
    public async Task<int> GetCurrentFtcSeasonAsync(CancellationToken cancellationToken = default)
    {
        var (_, ftc, _, _) = await LoadConfigItemAsync(cancellationToken);
        return ftc;
    }

    /// <summary>
    ///     Sets one or both current season years and stamps the update metadata. When both
    ///     years are supplied the item is written directly (creating it if necessary); when
    ///     only one is supplied it is merged with the stored value for the other program.
    ///     The read-modify-write is acceptable here because this table is edited rarely, by
    ///     one administrator at a time.
    /// </summary>
    public async Task<SeasonConfig> SetSeasonsAsync(int? frc, int? ftc, string updatedBy,
        CancellationToken cancellationToken = default)
    {
        if (!frc.HasValue && !ftc.HasValue)
            throw new ArgumentException("At least one of frc or ftc must be provided");

        int nextFrc, nextFtc;
        if (frc.HasValue && ftc.HasValue)
        {
            // Both programs supplied: write directly, no existing item required.
            nextFrc = frc.Value;
            nextFtc = ftc.Value;
        }
        else
        {
            // Single-program update: merge with the stored value for the other program.
            (nextFrc, nextFtc, _, _) = await LoadConfigItemAsync(cancellationToken);
            nextFrc = frc ?? nextFrc;
            nextFtc = ftc ?? nextFtc;
        }

        var updatedAt = DateTimeOffset.UtcNow;

        await dynamoDbClient.PutItemAsync(new PutItemRequest
        {
            TableName = _tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                ["ConfigKey"] = new() { S = ConfigKey },
                [FrcAttributeName] = new() { N = nextFrc.ToString() },
                [FtcAttributeName] = new() { N = nextFtc.ToString() },
                ["UpdatedBy"] = new() { S = updatedBy },
                ["UpdatedAt"] = new() { S = updatedAt.ToString("O") }
            }
        }, cancellationToken);

        logger.LogInformation("Current seasons updated by {UpdatedBy}: FRC {FrcYear}, FTC {FtcYear}",
            updatedBy, nextFrc, nextFtc);

        return new SeasonConfig(nextFrc, nextFtc, updatedBy, updatedAt.ToString("O"));
    }

    private async Task<(int Frc, int Ftc, string? UpdatedBy, string? UpdatedAt)> LoadConfigItemAsync(
        CancellationToken cancellationToken)
    {
        Dictionary<string, AttributeValue> item;
        try
        {
            var response = await dynamoDbClient.GetItemAsync(new GetItemRequest
            {
                TableName = _tableName,
                Key = new Dictionary<string, AttributeValue> { ["ConfigKey"] = new() { S = ConfigKey } },
                ConsistentRead = true
            }, cancellationToken);
            item = response.Item;
        }
        catch (ResourceNotFoundException ex)
        {
            // A missing table is a deployment problem, not a data problem — fail loudly
            // instead of silently running the high-scores jobs against a stale season.
            throw new InvalidOperationException(
                $"Config table '{_tableName}' does not exist — check the CDK deploy", ex);
        }

        var frc = ParseYearAttribute(item, FrcAttributeName);
        var ftc = ParseYearAttribute(item, FtcAttributeName);
        if (!frc.HasValue || !ftc.HasValue)
        {
            if (item.Count == 0)
                throw new InvalidOperationException(
                    $"Config item '{ConfigKey}' not found in table '{_tableName}' — recreate it per SEASON_CONFIG_PLAN.md");
            throw new InvalidOperationException(
                $"Config item '{ConfigKey}' in '{_tableName}' is missing valid FRC/FTC season attributes");
        }

        return (frc.Value, ftc.Value,
            item.GetValueOrDefault("UpdatedBy")?.S,
            item.GetValueOrDefault("UpdatedAt")?.S);
    }

    private static int? ParseYearAttribute(Dictionary<string, AttributeValue> item, string attributeName)
    {
        var value = item.GetValueOrDefault(attributeName)?.N;
        return int.TryParse(value, out var year) ? year : null;
    }
}
