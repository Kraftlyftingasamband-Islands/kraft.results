using KRAFT.Results.WebApi.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users;

internal static class PasswordResetLinkDbContextExtensions
{
    // Unknown, replaced, used and expired links all give the same error.
    internal static async Task<Result<PasswordResetLink>> GetUsablePasswordResetLinkAsync(
        this ResultsDbContext dbContext, string? token, DateTime now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token))
        {
            return UserErrors.PasswordResetLinkDead;
        }

        byte[] hash = PasswordResetToken.HashOf(token);

        PasswordResetLink? link = await dbContext.Set<PasswordResetLink>()
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        if (link is null || !link.IsUsable(now))
        {
            return UserErrors.PasswordResetLinkDead;
        }

        return link;
    }
}
