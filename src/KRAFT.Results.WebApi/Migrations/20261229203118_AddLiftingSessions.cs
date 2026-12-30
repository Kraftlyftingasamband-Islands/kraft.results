using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddLiftingSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LiftingSessions",
                schema: "dbo",
                columns: table => new
                {
                    LiftingSessionId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeetId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    WeighInFrom = table.Column<TimeOnly>(type: "time(0)", precision: 0, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiftingSessions", x => x.LiftingSessionId);
                    table.ForeignKey(
                        name: "FK_LiftingSessions_Meets",
                        column: x => x.MeetId,
                        principalSchema: "dbo",
                        principalTable: "Meets",
                        principalColumn: "MeetId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddColumn<int>(
                name: "LiftingSessionId",
                schema: "dbo",
                table: "LiftingGroups",
                type: "int",
                nullable: true);

            // One session for each part of a meet's day that has a group. Its weigh-in is the part's earliest on any
            // platform, else two hours before the part's earliest start; without either, the session is on the meet's first
            // day without a time.
            migrationBuilder.Sql("""
                WITH Parts AS (
                    SELECT MeetId, DayPart, COALESCE(MIN(WeighInFrom), DATEADD(hour, -2, MIN(StartsAt))) AS WeighInFrom
                    FROM dbo.LiftingGroups
                    GROUP BY MeetId, DayPart
                )
                INSERT INTO dbo.LiftingSessions (MeetId, Number, Day, WeighInFrom)
                SELECT
                    p.MeetId,
                    ROW_NUMBER() OVER (PARTITION BY p.MeetId ORDER BY p.DayPart),
                    CAST(COALESCE(p.WeighInFrom, m.StartDate) AS date),
                    CAST(p.WeighInFrom AS time(0))
                FROM Parts p
                JOIN dbo.Meets m ON m.MeetId = p.MeetId;
                """);

            migrationBuilder.Sql("""
                WITH Numbered AS (
                    SELECT
                        MeetId,
                        LiftingSessionId,
                        Number,
                        DENSE_RANK() OVER (PARTITION BY MeetId ORDER BY DayPart) AS SessionNumber,
                        ROW_NUMBER() OVER (PARTITION BY MeetId ORDER BY DayPart, Number, LiftingGroupId) AS NewNumber
                    FROM dbo.LiftingGroups
                )
                UPDATE g
                SET LiftingSessionId = s.LiftingSessionId, Number = g.NewNumber
                FROM Numbered g
                JOIN dbo.LiftingSessions s ON s.MeetId = g.MeetId AND s.Number = g.SessionNumber;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "LiftingSessionId",
                schema: "dbo",
                table: "LiftingGroups",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "DayPart",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "StartsAt",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "WeighInFrom",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "WeighInTo",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.CreateIndex(
                name: "IX_LiftingGroups_LiftingSessionId",
                schema: "dbo",
                table: "LiftingGroups",
                column: "LiftingSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_LiftingSessions_MeetId",
                schema: "dbo",
                table: "LiftingSessions",
                column: "MeetId");

            migrationBuilder.AddForeignKey(
                name: "FK_LiftingGroups_LiftingSessions",
                schema: "dbo",
                table: "LiftingGroups",
                column: "LiftingSessionId",
                principalSchema: "dbo",
                principalTable: "LiftingSessions",
                principalColumn: "LiftingSessionId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LiftingGroups_LiftingSessions",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.AddColumn<int>(
                name: "DayPart",
                schema: "dbo",
                table: "LiftingGroups",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // A day had two parts at most, so every session after the first becomes the second part.
            migrationBuilder.Sql("""
                UPDATE g
                SET DayPart = 1
                FROM dbo.LiftingGroups g
                JOIN dbo.LiftingSessions s ON s.LiftingSessionId = g.LiftingSessionId
                WHERE s.Number > 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_LiftingGroups_LiftingSessionId",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "LiftingSessionId",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropTable(
                name: "LiftingSessions",
                schema: "dbo");

            migrationBuilder.AddColumn<DateTime>(
                name: "StartsAt",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WeighInFrom",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WeighInTo",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);
        }
    }
}
