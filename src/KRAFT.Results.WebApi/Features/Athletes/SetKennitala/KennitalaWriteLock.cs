using KRAFT.Results.WebApi.Abstractions;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.SetKennitala;

// Saves of a kennitala run one at a time, so the uniqueness check holds until the save. A unique index
// violation would otherwise carry the digits into the logs through SQL Server's message. A session lock
// is used instead of a transaction because the save publishes AthleteResultInputsChangedEvent, whose
// handler reads the athlete through another connection and would wait on a transaction's row locks.
internal static class KennitalaWriteLock
{
    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-2000-to-2999
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int UniqueConstraintViolation = 2627;

    internal static Task<Result> RunAsync(DbContext dbContext, Func<Task<Result>> work, CancellationToken cancellationToken) =>
        RunAsync(dbContext, work, Result.Failure, cancellationToken);

    internal static async Task<TResult> RunAsync<TResult>(DbContext dbContext, Func<Task<TResult>> work, Func<Error, TResult> failure, CancellationToken cancellationToken)
        where TResult : Result
    {
        await dbContext.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            // sp_getapplock answers a negative status instead of failing; THROW turns a timeout into an error.
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                DECLARE @status int;
                EXEC @status = sp_getapplock @Resource = N'Athletes.Kennitala', @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 10000;
                IF @status < 0 THROW 50000, N'Timed out waiting to save a kennitala.', 1;
                """,
                cancellationToken);

            try
            {
                return await work();
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: DuplicateKeyInUniqueIndex or UniqueConstraintViolation })
            {
                return failure(KennitalaErrors.Taken);
            }
            finally
            {
                await dbContext.Database.ExecuteSqlRawAsync(
                    "EXEC sp_releaseapplock @Resource = N'Athletes.Kennitala', @LockOwner = N'Session';",
                    CancellationToken.None);
            }
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }
}
