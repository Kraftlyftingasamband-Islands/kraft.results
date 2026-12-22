using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class ClearTeamSettingsOnInternationalAndManualPlacesMeets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // An international meet, or one without automatic places, is never in the team competition and
            // never shows team points. Stored places and team points are left as they are.
            migrationBuilder.Sql(
                """
                UPDATE dbo.Meets
                SET IsInTeamCompetition = 0, ShowTeamPoints = 0
                WHERE IsInternational = 1 OR CalcPlaces = 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The cleared values are not kept, so they cannot be restored.
        }
    }
}
