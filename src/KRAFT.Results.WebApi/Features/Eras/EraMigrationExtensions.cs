using System.Globalization;

using Microsoft.EntityFrameworkCore.Migrations;

namespace KRAFT.Results.WebApi.Features.Eras;

internal static class EraMigrationExtensions
{
    /// <summary>
    /// Ends the era that contains the new era's start date the day before it, and adds the new era with its weight classes.
    /// The migration stops, before any change, when the new era conflicts with the stored ones. See docs/record-eras.md.
    /// </summary>
    internal static void StartNewEra(
        this MigrationBuilder migrationBuilder,
        NewEra era,
        IReadOnlyList<NewWeightClass> classes,
        string? replacedEraTitle = null)
    {
        ThrowIfInvalidList(classes);

        if (replacedEraTitle is not null)
        {
            NewEra.ThrowIfInvalidTitle(replacedEraTitle, nameof(replacedEraTitle));
        }

        string classRows = string.Join(",\n    ", classes.Select(ToSqlRow));
        string newReplacedTitle = replacedEraTitle is null ? "NULL" : MigrationText.ToSqlLiteral(replacedEraTitle);

        // Every integration test database, and every fresh local one, runs the migrations before it has any era
        migrationBuilder.Sql(
            $"""
            IF NOT EXISTS (SELECT 1 FROM dbo.Eras)
                RETURN;

            SET XACT_ABORT ON;

            DECLARE @Title nvarchar(50) = {MigrationText.ToSqlLiteral(era.Title)};
            DECLARE @Slug nvarchar(50) = {MigrationText.ToSqlLiteral(era.Slug)};
            DECLARE @StartDate date = {ToSqlLiteral(era.StartDate)};
            DECLARE @EndDate date = {ToSqlLiteral(era.EndDate)};
            DECLARE @ReplacedEraTitle nvarchar(50) = {newReplacedTitle};
            DECLARE @DayBefore date = DATEADD(day, -1, @StartDate);

            DECLARE @Classes TABLE (
                Position int NOT NULL PRIMARY KEY,
                Gender varchar(1) NOT NULL,
                Title nvarchar(50) NOT NULL,
                Slug nvarchar(20) NOT NULL,
                MinWeight numeric(18, 2) NOT NULL,
                MaxWeight numeric(18, 2) NOT NULL,
                JuniorsOnly bit NOT NULL,
                WeightCategoryId int NULL);

            INSERT INTO @Classes (Position, Gender, Title, Slug, MinWeight, MaxWeight, JuniorsOnly)
            VALUES
                {classRows};

            DECLARE @ReplacedEraId int = (SELECT MAX(EraId) FROM dbo.Eras WHERE @StartDate BETWEEN StartDate AND EndDate);

            -- The restored production database can have columns in another collation than its default, which @Classes uses
            UPDATE c
            SET WeightCategoryId = (
                SELECT TOP (1) wc.WeightCategoryId
                FROM dbo.WeightCategories wc
                WHERE wc.Gender COLLATE DATABASE_DEFAULT = c.Gender
                    AND wc.MinWeight = c.MinWeight
                    AND wc.MaxWeight = c.MaxWeight
                    AND wc.JuniorsOnly = c.JuniorsOnly
                ORDER BY
                    CASE WHEN EXISTS (
                        SELECT 1
                        FROM dbo.EraWeightCategories ewc
                        WHERE ewc.EraId = @ReplacedEraId AND ewc.WeightCategoryId = wc.WeightCategoryId) THEN 0 ELSE 1 END,
                    wc.WeightCategoryId)
            FROM @Classes c;

            DECLARE @Problem nvarchar(1900) = COALESCE(
                (SELECT TOP (1) CONCAT(N'era ''', COALESCE(Slug, Title), N''' already starts on ', CONVERT(nchar(10), @StartDate, 23))
                    FROM dbo.Eras
                    WHERE StartDate = @StartDate),
                (SELECT CONCAT(N'no era contains ', CONVERT(nchar(10), @StartDate, 23))
                    WHERE @ReplacedEraId IS NULL),
                (SELECT CONCAT(
                        N'more than one era contains ', CONVERT(nchar(10), @StartDate, 23), N': ',
                        STRING_AGG(CONCAT(N'''', COALESCE(Slug, Title), N''''), N', ') WITHIN GROUP (ORDER BY StartDate, EraId))
                    FROM dbo.Eras
                    WHERE @StartDate BETWEEN StartDate AND EndDate
                    HAVING COUNT(*) > 1),
                (SELECT TOP (1) CONCAT(N'era ''', COALESCE(Slug, Title), N''' starts within the new era, on ', CONVERT(nchar(10), StartDate, 23))
                    FROM dbo.Eras
                    WHERE StartDate > @StartDate AND StartDate <= @EndDate
                    ORDER BY StartDate),
                (SELECT TOP (1) CONCAT(N'the slug ''', @Slug, N''' is taken by another era')
                    FROM dbo.Eras
                    WHERE Slug = @Slug),
                (SELECT TOP (1) CONCAT(N'the slug ''', c.Slug, N''' of an added weight class is taken')
                    FROM @Classes c
                    WHERE c.WeightCategoryId IS NULL
                        AND EXISTS (SELECT 1 FROM dbo.WeightCategories wc WHERE wc.Slug COLLATE DATABASE_DEFAULT = c.Slug)
                    ORDER BY c.Position));

            IF @Problem IS NOT NULL
            BEGIN
                SET @Problem = CONCAT(N'Cannot start the record era ''', @Slug, N''': ', @Problem, N'.');
                THROW 50000, @Problem, 1;
            END;

            BEGIN TRANSACTION;

            UPDATE dbo.Eras
            SET EndDate = @DayBefore, Title = COALESCE(@ReplacedEraTitle, Title)
            WHERE EraId = @ReplacedEraId;

            UPDATE dbo.EraWeightCategories
            SET ToDate = @DayBefore
            WHERE EraId = @ReplacedEraId AND (ToDate IS NULL OR ToDate >= @StartDate);

            INSERT INTO dbo.Eras (Title, Slug, StartDate, EndDate)
            VALUES (@Title, @Slug, @StartDate, @EndDate);

            DECLARE @NewEraId int = SCOPE_IDENTITY();

            INSERT INTO dbo.WeightCategories (Title, Slug, MinWeight, MaxWeight, Gender, JuniorsOnly)
            SELECT Title, Slug, MinWeight, MaxWeight, Gender, JuniorsOnly
            FROM @Classes
            WHERE WeightCategoryId IS NULL
            ORDER BY Position;

            UPDATE c
            SET WeightCategoryId = wc.WeightCategoryId
            FROM @Classes c
            JOIN dbo.WeightCategories wc ON wc.Slug COLLATE DATABASE_DEFAULT = c.Slug
            WHERE c.WeightCategoryId IS NULL;

            INSERT INTO dbo.EraWeightCategories (EraId, WeightCategoryId, FromDate, ToDate)
            SELECT @NewEraId, WeightCategoryId, @StartDate, @EndDate
            FROM @Classes
            ORDER BY Position;

            COMMIT TRANSACTION;
            """);
    }

    private static void ThrowIfInvalidList(IReadOnlyList<NewWeightClass> classes)
    {
        if (classes.Count == 0)
        {
            throw new ArgumentException("The new era has no weight classes.", nameof(classes));
        }

        for (int i = 0; i < classes.Count; i++)
        {
            foreach (NewWeightClass other in classes.Skip(i + 1))
            {
                if (string.Equals(classes[i].Slug, other.Slug, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"Two weight classes have the slug '{other.Slug}'.", nameof(classes));
                }

                if (classes[i].IsSameClassAs(other))
                {
                    throw new ArgumentException(
                        $"Weight classes '{classes[i].Slug}' and '{other.Slug}' have the same gender, limits and juniors flag.",
                        nameof(classes));
                }
            }
        }
    }

    private static string ToSqlRow(NewWeightClass weightClass, int index)
    {
        string title = MigrationText.ToSqlLiteral(weightClass.Title);
        string slug = MigrationText.ToSqlLiteral(weightClass.Slug);
        int juniorsOnly = weightClass.JuniorsOnly ? 1 : 0;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"({index}, '{weightClass.Gender.Value}', {title}, {slug}, {weightClass.LowerLimit}, {weightClass.UpperLimit}, {juniorsOnly})");
    }

    private static string ToSqlLiteral(DateOnly date) => $"'{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}'";
}
