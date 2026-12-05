namespace GAToolAPI.Models;

/// <summary>Current season years for the FRC and FTC programs, plus who last updated them.</summary>
public record SeasonConfig(
    int Frc,
    int Ftc,
    string? UpdatedBy,
    string? UpdatedAt);

/// <summary>Request body for PUT /v3/system/seasons. At least one program year is required.</summary>
public record SetSeasonRequest(int? Frc, int? Ftc);
