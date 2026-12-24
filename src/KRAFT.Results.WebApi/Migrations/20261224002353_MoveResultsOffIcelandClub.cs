using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MoveResultsOffIcelandClub : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 'iceland' is not a club. Its history entries go first; when that leaves two entries in a row
            // with the same club, the newer goes and the older keeps its date and marks, as on
            // DELETE /athletes/{slug}/clubhistory/{id}. Results of 'iceland', and international results
            // without a club, then get the club in force on the meet date, or the first club when the meet
            // is before the first entry but in the same calendar year; otherwise none. The club goes last,
            // because the foreign keys from ClubHistory and Participations do not cascade.
            migrationBuilder.Sql("""
                DECLARE @IcelandClubId int = (SELECT TOP (1) TeamId FROM dbo.Teams WHERE Slug = 'iceland');

                IF @IcelandClubId IS NOT NULL
                BEGIN
                    DELETE FROM dbo.ClubHistory WHERE ClubId = @IcelandClubId;

                    WITH Entries AS (
                        SELECT ClubId,
                               LAG(ClubId) OVER (PARTITION BY AthleteId ORDER BY StartDate) AS PreviousClubId
                        FROM dbo.ClubHistory
                    )
                    DELETE FROM Entries WHERE ClubId = PreviousClubId;
                END;

                UPDATE p
                SET TeamId = COALESCE(
                    (SELECT TOP (1) e.ClubId
                     FROM dbo.ClubHistory e
                     WHERE e.AthleteId = p.AthleteId
                       AND e.StartDate <= CAST(m.StartDate AS date)
                     ORDER BY e.StartDate DESC),
                    (SELECT f.ClubId
                     FROM (SELECT TOP (1) e.ClubId, e.StartDate
                           FROM dbo.ClubHistory e
                           WHERE e.AthleteId = p.AthleteId
                           ORDER BY e.StartDate) AS f
                     WHERE YEAR(f.StartDate) = YEAR(m.StartDate)))
                FROM dbo.Participations p
                INNER JOIN dbo.Meets m ON m.MeetId = p.MeetId
                WHERE p.TeamId = @IcelandClubId
                   OR (p.TeamId IS NULL AND m.IsInternational = 1);

                DELETE FROM dbo.Teams WHERE TeamId = @IcelandClubId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The moved clubs and the deleted club and history entries are not recorded, so nothing is restored.
        }
    }
}
