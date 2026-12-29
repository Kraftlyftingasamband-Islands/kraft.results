using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

/// <summary>
/// Makes transactions that check for a lifter's registration and then write one take turns. Under serializable
/// isolation, two such checks for different lifters can hold the same key-range lock and each wait for the other
/// before inserting, so one fails as a deadlock and is answered as if the lifter were already registered.
/// </summary>
internal static class NominationWriteLock
{
    internal static async Task AcquireAsync(ResultsDbContext dbContext, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The nomination write lock is owned by a transaction; begin one first.");
        }

        await dbContext.Database.ExecuteSqlRawAsync(
            """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = N'KRAFT.Nominations.Write',
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 30000;
            IF @result < 0
                THROW 50000, 'Could not acquire the nomination write lock.', 1;
            """,
            cancellationToken);
    }
}
