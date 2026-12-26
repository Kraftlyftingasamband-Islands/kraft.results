using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users;

internal sealed class PlainTextPasswordHasher
{
    private PlainTextPasswordHasher()
    {
    }

    internal static async Task<int> HashRemainingAsync(ResultsDbContext dbContext, ILogger logger, CancellationToken cancellationToken)
    {
        List<User> users = await dbContext.Set<User>().ToListAsync(cancellationToken);

        // Password.HashStored refuses a blank value, and IsHashed cannot be translated to SQL.
        List<User> plainTextUsers = users
            .Where(user => !string.IsNullOrWhiteSpace(user.Password.Value) && !user.Password.IsHashed)
            .ToList();

        foreach (User user in plainTextUsers)
        {
            user.Password = Password.HashStored(user.Password.Value).FromResult();
        }

        if (plainTextUsers.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Hashed {Count} plain-text passwords at startup", plainTextUsers.Count);

        return plainTextUsers.Count;
    }
}
