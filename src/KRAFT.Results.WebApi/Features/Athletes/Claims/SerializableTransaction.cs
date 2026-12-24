using System.Data;

using KRAFT.Results.WebApi.Abstractions;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class SerializableTransaction
{
    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-2000-to-2999
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int UniqueConstraintViolation = 2627;

    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-1000-to-1999
    private const int Deadlock = 1205;

    // Serializable so two requests that check and change claims at once cannot both pass the check.
    // The loser of a race hits a unique index or is chosen as a deadlock victim; both mean someone else
    // changed the claims first, and the caller gets the given conflict.
    internal static async Task<Result> RunAsync(
        DbContext dbContext,
        Error conflict,
        Func<Task<Result>> work,
        CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction =
                await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            try
            {
                Result result = await work();

                if (result.IsSuccess)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return result;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: DuplicateKeyInUniqueIndex or UniqueConstraintViolation })
            {
                return Result.Failure(conflict);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                return Result.Failure(conflict);
            }
        });
    }

    // EF Core wraps the SqlException, once or twice depending on where the deadlock hits.
    internal static bool IsDeadlock(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: Deadlock })
            {
                return true;
            }
        }

        return false;
    }
}
