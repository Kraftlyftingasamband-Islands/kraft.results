namespace KRAFT.Results.Contracts.Athletes;

/// <summary>The athlete's kennitala as DDMMYY-NNNN, or null when none is saved.</summary>
public sealed record class AthleteKennitala(string? Kennitala);
