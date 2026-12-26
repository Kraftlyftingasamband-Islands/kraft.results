namespace KRAFT.Results.Contracts.Users;

public sealed record class CheckPasswordResetLinkCommand(
    string Token);
