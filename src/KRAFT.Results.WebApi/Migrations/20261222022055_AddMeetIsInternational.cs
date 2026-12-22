using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetIsInternational : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInternational",
                schema: "dbo",
                table: "Meets",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_IsInternational");

            // International is who runs the meet, guessed for existing meets from their title and place.
            // Titles are padded with spaces so a whole-word term can be bounded by any non-letter, non-digit
            // character or by the title's start or end. Icelandic letters are listed so that they count as letters
            // under any collation. A NULL Location never matches.
            migrationBuilder.Sql(
                """
                UPDATE dbo.Meets
                SET IsInternational = 1
                WHERE N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]ipf[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]epf[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]npf[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]wepf[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]iwga[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]world[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]european[^0-9a-záéíóúýþæöð]%'
                    OR N' ' + LOWER(Title) + N' ' LIKE N'%[^0-9a-záéíóúýþæöð]nordic[^0-9a-záéíóúýþæöð]%'
                    OR LOWER(Title) LIKE N'%heimsmeist%'
                    OR LOWER(Title) LIKE N'%heimsleik%'
                    OR LOWER(Title) LIKE N'%evrópum%'
                    OR LOWER(Title) LIKE N'%norðurlanda%'
                    OR LOWER(Title) LIKE N'%smáþjóð%'
                    OR LOWER(Title) LIKE N'%sheffield%'
                    OR LOWER(Title) LIKE N'%special olympics%'
                    OR LOWER(Title) LIKE N'%arnold%'
                    OR LOWER(Location) LIKE N'%norway%'
                    OR LOWER(Location) LIKE N'%sweden%'
                    OR LOWER(Location) LIKE N'%denmark%'
                    OR LOWER(Location) LIKE N'%danmörk%'
                    OR LOWER(Location) LIKE N'%scotland%'
                    OR LOWER(Location) LIKE N'%england%'
                    OR LOWER(Location) LIKE N'%usa%'
                    OR LOWER(Location) LIKE N'%kingdom%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsInternational",
                schema: "dbo",
                table: "Meets")
                .Annotation("Relational:DefaultConstraintName", "DF_Meets_IsInternational");
        }
    }
}
