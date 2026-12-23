using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class ParticipationClubNoCascadeDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Participations_Teams",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.AddForeignKey(
                name: "FK_Participations_Teams",
                schema: "dbo",
                table: "Participations",
                column: "TeamId",
                principalSchema: "dbo",
                principalTable: "Teams",
                principalColumn: "TeamId",
                onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Participations_Teams",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.AddForeignKey(
                name: "FK_Participations_Teams",
                schema: "dbo",
                table: "Participations",
                column: "TeamId",
                principalSchema: "dbo",
                principalTable: "Teams",
                principalColumn: "TeamId",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
