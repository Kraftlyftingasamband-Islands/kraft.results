using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

/// <summary>
/// Serializes transactions that write record rows against transactions that delete the attempts those rows reference.
/// Without it, a slot rebuild can insert a record for an attempt that a concurrent participant removal is deleting,
/// and one of the two fails on FK_Records_Attempts.
/// </summary>
internal static class RecordWriteLock
{
    internal static async Task AcquireAsync(ResultsDbContext dbContext, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The record write lock is owned by a transaction; begin one first.");
        }

        await dbContext.Database.ExecuteSqlRawAsync(
            """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = N'KRAFT.Records.Write',
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 30000;
            IF @result < 0
                THROW 50000, 'Could not acquire the record write lock.', 1;
            """,
            cancellationToken);
    }
}
