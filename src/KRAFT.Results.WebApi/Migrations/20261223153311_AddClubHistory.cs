using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddClubHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClubHistory",
                schema: "dbo",
                columns: table => new
                {
                    ClubHistoryEntryId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AthleteId = table.Column<int>(type: "int", nullable: false),
                    ClubId = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsEstimated = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    HasBoardExemption = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClubHistory", x => x.ClubHistoryEntryId);
                    table.ForeignKey(
                        name: "FK_ClubHistory_Athletes",
                        column: x => x.AthleteId,
                        principalSchema: "dbo",
                        principalTable: "Athletes",
                        principalColumn: "AthleteId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ClubHistory_Teams",
                        column: x => x.ClubId,
                        principalSchema: "dbo",
                        principalTable: "Teams",
                        principalColumn: "TeamId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClubHistory_AthleteId_StartDate",
                schema: "dbo",
                table: "ClubHistory",
                columns: new[] { "AthleteId", "StartDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClubHistory_ClubId",
                schema: "dbo",
                table: "ClubHistory",
                column: "ClubId");

            // Result-based entries: one club per athlete and meet date (the highest ParticipationId wins),
            // an entry each time the club differs from the previous result's club. A later entry starts on
            // 1 January when the previous result with a club is from an earlier year. The 'iceland' club,
            // a placeholder for lifters with no known club, never enters a history.
            migrationBuilder.Sql("""
                DECLARE @IcelandClubId int = (SELECT TOP (1) TeamId FROM dbo.Teams WHERE Slug = 'iceland');

                WITH Results AS (
                    SELECT p.AthleteId,
                           p.TeamId AS ClubId,
                           CAST(m.StartDate AS date) AS ResultDate,
                           ROW_NUMBER() OVER (PARTITION BY p.AthleteId, CAST(m.StartDate AS date) ORDER BY p.ParticipationId DESC) AS RowNumber
                    FROM dbo.Participations p
                    INNER JOIN dbo.Meets m ON m.MeetId = p.MeetId
                    WHERE p.TeamId IS NOT NULL
                      AND (@IcelandClubId IS NULL OR p.TeamId <> @IcelandClubId)
                ),
                ResultDays AS (
                    SELECT AthleteId,
                           ClubId,
                           ResultDate,
                           LAG(ClubId) OVER (PARTITION BY AthleteId ORDER BY ResultDate) AS PreviousClubId,
                           LAG(ResultDate) OVER (PARTITION BY AthleteId ORDER BY ResultDate) AS PreviousResultDate
                    FROM Results
                    WHERE RowNumber = 1
                )
                INSERT INTO dbo.ClubHistory (AthleteId, ClubId, StartDate, IsEstimated, HasBoardExemption)
                SELECT AthleteId,
                       ClubId,
                       CASE
                           WHEN PreviousResultDate IS NULL THEN ResultDate
                           WHEN YEAR(PreviousResultDate) < YEAR(ResultDate) THEN DATEFROMPARTS(YEAR(ResultDate), 1, 1)
                           ELSE ResultDate
                       END,
                       0,
                       0
                FROM ResultDays
                WHERE PreviousClubId IS NULL OR PreviousClubId <> ClubId;
                """);

            // The stored club, when no result shows it, gets an estimated entry: from the later of the
            // creation and modification dates, and no earlier than the day after the last result with a club.
            migrationBuilder.Sql("""
                DECLARE @IcelandClubId int = (SELECT TOP (1) TeamId FROM dbo.Teams WHERE Slug = 'iceland');

                WITH LatestEntries AS (
                    SELECT AthleteId,
                           ClubId,
                           ROW_NUMBER() OVER (PARTITION BY AthleteId ORDER BY StartDate DESC) AS RowNumber
                    FROM dbo.ClubHistory
                ),
                LastResults AS (
                    SELECT p.AthleteId, MAX(CAST(m.StartDate AS date)) AS LastResultDate
                    FROM dbo.Participations p
                    INNER JOIN dbo.Meets m ON m.MeetId = p.MeetId
                    WHERE p.TeamId IS NOT NULL
                      AND (@IcelandClubId IS NULL OR p.TeamId <> @IcelandClubId)
                    GROUP BY p.AthleteId
                )
                INSERT INTO dbo.ClubHistory (AthleteId, ClubId, StartDate, IsEstimated, HasBoardExemption)
                SELECT a.AthleteId,
                       a.TeamId,
                       (SELECT MAX(d.Value)
                        FROM (VALUES (CAST(a.CreatedOn AS date)),
                                     (CAST(a.ModifiedOn AS date)),
                                     (DATEADD(day, 1, lr.LastResultDate))) AS d(Value)),
                       1,
                       0
                FROM dbo.Athletes a
                LEFT JOIN LatestEntries le ON le.AthleteId = a.AthleteId AND le.RowNumber = 1
                LEFT JOIN LastResults lr ON lr.AthleteId = a.AthleteId
                WHERE a.TeamId IS NOT NULL
                  AND (@IcelandClubId IS NULL OR a.TeamId <> @IcelandClubId)
                  AND (le.ClubId IS NULL OR le.ClubId <> a.TeamId);
                """);

            // The production schema predates EF, so every foreign key, index and default constraint on
            // Athletes.TeamId is dropped by lookup rather than by the names the initial migration recorded.
            migrationBuilder.Sql("""
                DECLARE @Statement nvarchar(max);

                DECLARE TeamIdDependencies CURSOR LOCAL FAST_FORWARD FOR
                    SELECT N'ALTER TABLE [dbo].[Athletes] DROP CONSTRAINT ' + QUOTENAME(fk.name)
                    FROM sys.foreign_keys fk
                    INNER JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
                    INNER JOIN sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
                    WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Athletes') AND c.name = N'TeamId'
                    UNION
                    SELECT N'DROP INDEX ' + QUOTENAME(i.name) + N' ON [dbo].[Athletes]'
                    FROM sys.indexes i
                    INNER JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                    INNER JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                    WHERE i.object_id = OBJECT_ID(N'dbo.Athletes') AND c.name = N'TeamId'
                    UNION
                    SELECT N'ALTER TABLE [dbo].[Athletes] DROP CONSTRAINT ' + QUOTENAME(dc.name)
                    FROM sys.default_constraints dc
                    INNER JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
                    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.Athletes') AND c.name = N'TeamId';

                OPEN TeamIdDependencies;
                FETCH NEXT FROM TeamIdDependencies INTO @Statement;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    EXEC sp_executesql @Statement;
                    FETCH NEXT FROM TeamIdDependencies INTO @Statement;
                END;
                CLOSE TeamIdDependencies;
                DEALLOCATE TeamIdDependencies;
                """);

            migrationBuilder.DropColumn(
                name: "TeamId",
                schema: "dbo",
                table: "Athletes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TeamId",
                schema: "dbo",
                table: "Athletes",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE a
                SET TeamId = (
                    SELECT TOP (1) e.ClubId
                    FROM dbo.ClubHistory e
                    WHERE e.AthleteId = a.AthleteId
                      AND e.StartDate <= CAST(SYSUTCDATETIME() AS date)
                    ORDER BY e.StartDate DESC)
                FROM dbo.Athletes a;
                """);

            migrationBuilder.DropTable(
                name: "ClubHistory",
                schema: "dbo");

            migrationBuilder.CreateIndex(
                name: "IX_Athletes_TeamId",
                schema: "dbo",
                table: "Athletes",
                column: "TeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_Athletes_Teams",
                schema: "dbo",
                table: "Athletes",
                column: "TeamId",
                principalSchema: "dbo",
                principalTable: "Teams",
                principalColumn: "TeamId");
        }
    }
}
