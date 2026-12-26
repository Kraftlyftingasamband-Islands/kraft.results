namespace KRAFT.Results.Contracts.Users;

public sealed record class CreatedPasswordResetLink(
    string Token,
    DateTime ExpiresAt);
