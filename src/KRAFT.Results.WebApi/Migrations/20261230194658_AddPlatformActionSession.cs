using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformActionSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LiftingSessionId",
                schema: "dbo",
                table: "PlatformActions",
                type: "int",
                nullable: true);

            // An action kept before counts for the session its lifter is in now, unless the lifter has left the platform.
            migrationBuilder.Sql("""
                UPDATE a
                SET LiftingSessionId = g.LiftingSessionId
                FROM dbo.PlatformActions a
                JOIN dbo.Participations p ON p.ParticipationId = a.ParticipationId
                JOIN dbo.LiftingGroups g ON g.LiftingGroupId = p.LiftingGroupId AND g.PlatformId = a.PlatformId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LiftingSessionId",
                schema: "dbo",
                table: "PlatformActions");
        }
    }
}
