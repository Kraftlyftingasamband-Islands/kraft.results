using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetRegistrationOpensOnAndIsChampionship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsChampionship",
                schema: "dbo",
                table: "Meets",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_IsChampionship");

            migrationBuilder.AddColumn<DateOnly>(
                name: "RegistrationOpensOn",
                schema: "dbo",
                table: "Meets",
                type: "date",
                nullable: true);

            // Domestic championships, by KRAFT's naming. The comparison ignores case under the database's case-insensitive collation.
            migrationBuilder.Sql(
                """
                UPDATE dbo.Meets
                SET IsChampionship = 1
                WHERE IsInternational = 0
                    AND (LTRIM(Title) LIKE N'Íslandsmeistaramót%'
                        OR LTRIM(Title) LIKE N'Bikarmeistaramót%'
                        OR LTRIM(Title) LIKE N'Bikarmót%');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsChampionship",
                schema: "dbo",
                table: "Meets")
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_IsChampionship");

            migrationBuilder.DropColumn(
                name: "RegistrationOpensOn",
                schema: "dbo",
                table: "Meets");
        }
    }
}
