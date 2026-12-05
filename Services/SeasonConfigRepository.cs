using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using GAToolAPI.Models;

namespace GAToolAPI.Services;

/// <summary>
///     Reads and writes system configuration values from the <c>gatool-config</c> DynamoDB
///     table. Currently owns the current FRC / FTC season values, which were previously
///     stored in Secrets Manager as <c>FRCCurrentSeason</c> / <c>FTCCurrentSeason</c>.
///     Reads fall back to those secrets while the config item has not been seeded yet
///     (or when running locally without the table); remove the fallback once seeded.
/// </summary>
public class SeasonConfigRepository(
    IAmazonDynamoDB dynamoDbClient,
    IConfiguration configuration,
    ISecretProvider secretProvider,
    ILogger<SeasonConfigRepository> logger)
{
    private const string ConfigKey = "seasons";
    private const string FrcAttributeName = "FRC";
    private const string FtcAttributeName = "FTC";
    private const string FrcSecretName = "FRCCurrentSeason";
    private const string FtcSecretName = "FTCCurrentSeason";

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
    ///     Sets one or both current season years and stamps the update metadata. Reads the
    ///     existing values first (falling back to secrets) so the untouched program keeps its
    ///     current value. The read-modify-write is acceptable here because this table is
    ///     edited rarely, by one administrator at a time.
    /// </summary>
    public async Task<SeasonConfig> SetSeasonsAsync(int? frc, int? ftc, string updatedBy,
        CancellationToken cancellationToken = default)
    {
        if (!frc.HasValue && !ftc.HasValue)
            throw new ArgumentException("At least one of frc or ftc must be provided");

        var (currentFrc, currentFtc, _, _) = await LoadConfigItemAsync(cancellationToken);
        var nextFrc = frc ?? currentFrc;
        var nextFtc = ftc ?? currentFtc;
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
        Dictionary<string, AttributeValue>? item = null;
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
        catch (ResourceNotFoundException)
        {
            // Table has not been created yet (config stack not deployed, or local dev).
            logger.LogWarning("Config table {Table} does not exist; falling back to Secrets Manager",
                _tableName);
        }

        if (item is { Count: > 0 })
        {
            var frc = ParseYearAttribute(item, FrcAttributeName);
            var ftc = ParseYearAttribute(item, FtcAttributeName);
            if (frc.HasValue && ftc.HasValue)
                return (frc.Value, ftc.Value,
                    item.GetValueOrDefault("UpdatedBy")?.S,
                    item.GetValueOrDefault("UpdatedAt")?.S);

            logger.LogWarning(
                "Config item '{ConfigKey}' in {Table} is missing season attributes; falling back to Secrets Manager",
                ConfigKey, _tableName);
        }
        else
        {
            logger.LogWarning("Config item '{ConfigKey}' not found in {Table}; falling back to Secrets Manager",
                ConfigKey, _tableName);
        }

        // ── Transition fallback ─────────────────────────────────────────
        // The legacy secrets hold the current values until the item is seeded.
        // TODO: remove once the gatool-config item is seeded and the secrets are retired.
        var frcSecret = await secretProvider.GetSecretAsync(FrcSecretName, cancellationToken);
        var ftcSecret = await secretProvider.GetSecretAsync(FtcSecretName, cancellationToken);
        return (int.Parse(frcSecret), int.Parse(ftcSecret), null, null);
    }

    private static int? ParseYearAttribute(Dictionary<string, AttributeValue> item, string attributeName)
    {
        var value = item.GetValueOrDefault(attributeName)?.N;
        return int.TryParse(value, out var year) ? year : null;
    }
}
