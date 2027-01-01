namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AthleteBan(int BanId, DateOnly From, DateOnly To);
