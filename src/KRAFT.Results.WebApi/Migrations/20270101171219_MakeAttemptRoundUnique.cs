using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MakeAttemptRoundUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Attempts_ParticipationId_DisciplineId_Round",
                schema: "dbo",
                table: "Attempts",
                columns: new[] { "ParticipationId", "DisciplineId", "Round" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Attempts_ParticipationId_DisciplineId_Round",
                schema: "dbo",
                table: "Attempts");
        }
    }
}
