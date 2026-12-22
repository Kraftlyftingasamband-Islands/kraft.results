using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MakeMeetSlugUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Within each group of meets sharing a slug, the meet with the most participations keeps it
            // (ties: lowest MeetId). Each other meet, in that order, takes the first free "-N" suffix, N >= 2.
            // A base that does not fit beside its suffix is cut, and its trailing hyphens trimmed, as Slug.WithFirstFreeSuffix does.
            migrationBuilder.Sql(
                """
                DECLARE @Renames TABLE (Seq int IDENTITY(1, 1) PRIMARY KEY, MeetId int NOT NULL, BaseSlug nvarchar(100) NOT NULL);

                INSERT INTO @Renames (MeetId, BaseSlug)
                SELECT Ranked.MeetId, Ranked.Slug
                FROM (
                    SELECT m.MeetId,
                        m.Slug,
                        ROW_NUMBER() OVER (
                            PARTITION BY m.Slug
                            ORDER BY (SELECT COUNT(*) FROM dbo.Participations p WHERE p.MeetId = m.MeetId) DESC, m.MeetId) AS SlugRank
                    FROM dbo.Meets m) AS Ranked
                WHERE Ranked.SlugRank > 1
                ORDER BY Ranked.Slug, Ranked.SlugRank;

                DECLARE @Seq int = 1;
                DECLARE @Count int = (SELECT COUNT(*) FROM @Renames);
                DECLARE @MeetId int;
                DECLARE @BaseSlug nvarchar(100);
                DECLARE @Number int;
                DECLARE @Suffix nvarchar(12);
                DECLARE @Candidate nvarchar(100);

                WHILE @Seq <= @Count
                BEGIN
                    SELECT @MeetId = MeetId, @BaseSlug = BaseSlug FROM @Renames WHERE Seq = @Seq;
                    SET @Number = 2;

                    WHILE 1 = 1
                    BEGIN
                        SET @Suffix = N'-' + CAST(@Number AS nvarchar(11));
                        SET @Candidate = @BaseSlug;

                        IF LEN(@Candidate) > 100 - LEN(@Suffix)
                        BEGIN
                            SET @Candidate = LEFT(@Candidate, 100 - LEN(@Suffix));

                            WHILE RIGHT(@Candidate, 1) = N'-'
                            BEGIN
                                SET @Candidate = LEFT(@Candidate, LEN(@Candidate) - 1);
                            END
                        END

                        SET @Candidate = @Candidate + @Suffix;

                        IF NOT EXISTS (SELECT 1 FROM dbo.Meets WHERE Slug = @Candidate)
                        BEGIN
                            BREAK;
                        END

                        SET @Number = @Number + 1;
                    END

                    UPDATE dbo.Meets SET Slug = @Candidate WHERE MeetId = @MeetId;
                    SET @Seq = @Seq + 1;
                END
                """);

            migrationBuilder.DropIndex(
                name: "IX_Meets_Slug_Unique",
                schema: "dbo",
                table: "Meets");

            migrationBuilder.CreateIndex(
                name: "IX_Meets_Slug_Unique",
                schema: "dbo",
                table: "Meets",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The renamed slugs stay: the old duplicates cannot be told apart to restore them.
            migrationBuilder.DropIndex(
                name: "IX_Meets_Slug_Unique",
                schema: "dbo",
                table: "Meets");

            migrationBuilder.CreateIndex(
                name: "IX_Meets_Slug_Unique",
                schema: "dbo",
                table: "Meets",
                column: "Slug");
        }
    }
}
