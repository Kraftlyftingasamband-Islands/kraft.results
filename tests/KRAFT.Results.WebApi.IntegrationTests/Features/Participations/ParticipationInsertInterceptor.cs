using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations;

// Runs the given step once, just before the next insert into Participations is sent to the database.
internal sealed class ParticipationInsertInterceptor : DbCommandInterceptor
{
    private Func<DbCommand, Task>? _beforeInsert;

    public void BeforeNextInsert(Func<DbCommand, Task> step) => Volatile.Write(ref _beforeInsert, step);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("INSERT INTO [dbo].[Participations]", StringComparison.Ordinal)
            && Interlocked.Exchange(ref _beforeInsert, null) is { } step)
        {
            await step(command);
        }

        return result;
    }
}
