using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MakeParticipationAthleteUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsLegacyDuplicate",
                schema: "dbo",
                table: "Participations",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_Participations_IsLegacyDuplicate");

            // A call of its own: SQL Server compiles a batch before it runs, so the new column must already exist.
            migrationBuilder.Sql(
                """
                UPDATE p
                SET IsLegacyDuplicate = 1
                FROM dbo.Participations p
                WHERE EXISTS (
                    SELECT 1
                    FROM dbo.Participations earlier
                    WHERE earlier.MeetId = p.MeetId
                        AND earlier.AthleteId = p.AthleteId
                        AND earlier.ParticipationId < p.ParticipationId);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Participations_MeetId_AthleteId",
                schema: "dbo",
                table: "Participations",
                columns: new[] { "MeetId", "AthleteId" },
                unique: true,
                filter: "[IsLegacyDuplicate] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Participations_MeetId_AthleteId",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "IsLegacyDuplicate",
                schema: "dbo",
                table: "Participations")
                .Annotation("Relational:DefaultConstraintName", "DF_Participations_IsLegacyDuplicate");
        }
    }
}
