using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Users;

internal sealed class PasswordResetLink
{
    internal const int TokenHashLength = 32;

    internal static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    // For EF Core
    private PasswordResetLink()
    {
    }

    public int PasswordResetLinkId { get; private set; }

    public int UserId { get; private set; }

    public byte[] TokenHash { get; private set; } = null!;

    public DateTime CreatedOn { get; private set; }

    public DateTime ExpiresOn { get; private set; }

    public DateTime? UsedOn { get; private set; }

    internal static PasswordResetLink Create(User user, PasswordResetToken token, DateTime now) =>
        new()
        {
            UserId = user.UserId,
            TokenHash = token.Hash,
            CreatedOn = now,
            ExpiresOn = now + Lifetime,
        };

    internal bool IsUsable(DateTime now) => UsedOn is null && now < ExpiresOn;

    internal Result Use(DateTime now)
    {
        if (!IsUsable(now))
        {
            return UserErrors.PasswordResetLinkDead;
        }

        UsedOn = now;

        return Result.Success();
    }
}
