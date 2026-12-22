using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MarkReykjavikInternationalGamesInternational : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Lifters at these Reykjavík International Games competed for their countries, not clubs.
            // An international meet is never in the team competition and never shows team points
            // (DOMAIN.md § Domestic and international meets), so both settings are switched off with it.
            migrationBuilder.Sql(
                """
                UPDATE dbo.Meets
                SET IsInternational = 1, IsInTeamCompetition = 0, ShowTeamPoints = 0
                WHERE Slug IN ('RIG', 'rig-2017', 'rig-2023', 'reykjavik-international-games-2024');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous values are not kept, so they cannot be restored.
        }
    }
}
