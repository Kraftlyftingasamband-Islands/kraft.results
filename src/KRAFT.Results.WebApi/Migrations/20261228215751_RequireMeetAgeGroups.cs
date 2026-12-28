using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class RequireMeetAgeGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DOMAIN.md § Meet age groups: every meet gets the groups of its lifters, and a meet with none
            // stored also the groups its title names, or all three when neither names any.
            // The title rule is MeetAgeGroupsExtensions.FromTitle; whole words are matched by padding the title.
            migrationBuilder.Sql(
                """
                WITH Lifters AS (
                    SELECT p.MeetId, ac.Slug
                    FROM dbo.Participations p
                    JOIN dbo.AgeCategories ac ON ac.AgeCategoryId = p.AgeCategoryId
                    UNION ALL
                    SELECT n.MeetId, ac.Slug
                    FROM dbo.Nominations n
                    JOIN dbo.AgeCategories ac ON ac.AgeCategoryId = n.AgeCategoryId
                    WHERE n.ParticipationId IS NULL
                        AND n.WithdrawnOn IS NULL
                        AND (n.RequestedOn IS NULL OR n.ApprovedOn IS NOT NULL)
                ),
                LifterGroups AS (
                    SELECT MeetId, SUM(DISTINCT CASE
                        WHEN Slug IN (N'subjunior', N'junior') THEN 1
                        WHEN Slug = N'open' THEN 2
                        WHEN Slug IN (N'masters1', N'masters2', N'masters3', N'masters4') THEN 4
                        ELSE 0 END) AS AgeGroups
                    FROM Lifters
                    GROUP BY MeetId
                ),
                Backfill AS (
                    SELECT m.MeetId, m.AgeGroups AS Stored, ISNULL(lg.AgeGroups, 0) AS FromLifters, t.FromTitle
                    FROM dbo.Meets m
                    LEFT JOIN LifterGroups lg ON lg.MeetId = m.MeetId
                    CROSS APPLY (SELECT m.Title COLLATE Latin1_General_100_CI_AS AS Title,
                        N' ' + m.Title COLLATE Latin1_General_100_CI_AS + N' ' AS Padded) x
                    CROSS APPLY (SELECT
                        CASE WHEN x.Title LIKE N'%ungling%' OR x.Title LIKE N'%ungmenn%' OR x.Title LIKE N'%dreng%'
                            OR x.Title LIKE N'%stúlkn%' OR x.Title LIKE N'%junior%' OR x.Title LIKE N'%ungdom%'
                            OR x.Title LIKE N'%youth%' OR x.Padded LIKE N'%[^a-z0-9]jr[^a-z0-9]%' THEN 1 ELSE 0 END
                        | CASE WHEN x.Title LIKE N'%opnum flokki%' OR x.Title LIKE N'%opinn flokk%'
                            OR x.Padded LIKE N'%[^a-z0-9]open[^a-z0-9]%' THEN 2 ELSE 0 END
                        | CASE WHEN x.Title LIKE N'%öldung%' OR x.Title LIKE N'%master%' THEN 4 ELSE 0 END AS FromTitle) t
                )
                UPDATE m
                SET AgeGroups = CASE
                    WHEN b.Stored <> 0 THEN b.Stored | b.FromLifters
                    WHEN (b.FromTitle | b.FromLifters) <> 0 THEN b.FromTitle | b.FromLifters
                    ELSE 7 END
                FROM dbo.Meets m
                JOIN Backfill b ON b.MeetId = m.MeetId;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "AgeGroups",
                schema: "dbo",
                table: "Meets",
                type: "int",
                nullable: false,
                defaultValue: 2,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0)
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_AgeGroups")
                .OldAnnotation("Relational:DefaultConstraintName", "DF_Meets_AgeGroups");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "AgeGroups",
                schema: "dbo",
                table: "Meets",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 2)
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_AgeGroups")
                .OldAnnotation("Relational:DefaultConstraintName", "DF_Meets_AgeGroups");
        }
    }
}
