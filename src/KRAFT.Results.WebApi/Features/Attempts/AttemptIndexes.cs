using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Attempts;

internal static class AttemptIndexes
{
    internal const string RoundUnique = "IX_Attempts_ParticipationId_DisciplineId_Round";

    // Another request stored the same attempt between the handler's look among the loaded attempts and its save.
    internal static bool IsRoundTaken(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 } sqlException
        && sqlException.Message.Contains(RoundUnique, StringComparison.Ordinal);
}
