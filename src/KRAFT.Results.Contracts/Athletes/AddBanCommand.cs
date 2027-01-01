namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AddBanCommand(DateOnly From, DateOnly To);
