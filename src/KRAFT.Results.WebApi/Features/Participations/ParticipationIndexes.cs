using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Participations;

internal static class ParticipationIndexes
{
    internal const string AthleteUnique = "IX_Participations_MeetId_AthleteId";

    // Another request added the same lifter to the meet between the handler's check and its save.
    internal static bool IsAthleteTaken(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 } sqlException
        && sqlException.Message.Contains(AthleteUnique, StringComparison.Ordinal);
}
