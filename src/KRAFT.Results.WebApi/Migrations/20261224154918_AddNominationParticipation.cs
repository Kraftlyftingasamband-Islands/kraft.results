using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddNominationParticipation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParticipationId",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            // Links each active registration to the participation its lifter already has in the meet (the first, should
            // there be two).
            migrationBuilder.Sql(
                """
                UPDATE n
                SET n.ParticipationId = p.ParticipationId
                FROM dbo.Nominations AS n
                CROSS APPLY (
                    SELECT MIN(pa.ParticipationId) AS ParticipationId
                    FROM dbo.Participations AS pa
                    WHERE pa.MeetId = n.MeetId AND pa.AthleteId = n.AthleteId
                ) AS p
                WHERE n.WithdrawnOn IS NULL AND p.ParticipationId IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_ParticipationId",
                schema: "dbo",
                table: "Nominations",
                column: "ParticipationId",
                unique: true,
                filter: "[ParticipationId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Nominations_Participations",
                schema: "dbo",
                table: "Nominations",
                column: "ParticipationId",
                principalSchema: "dbo",
                principalTable: "Participations",
                principalColumn: "ParticipationId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Nominations_Participations",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropIndex(
                name: "IX_Nominations_ParticipationId",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "ParticipationId",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
