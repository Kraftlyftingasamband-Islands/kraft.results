namespace KRAFT.Results.Contracts.Athletes;

/// <summary>Ten digits, with or without a hyphen after the sixth. Null removes the saved kennitala.</summary>
public sealed record class SetAthleteKennitalaCommand(string? Kennitala);
