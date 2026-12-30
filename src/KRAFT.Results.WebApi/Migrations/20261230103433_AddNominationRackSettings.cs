using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddNominationRackSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BenchBlocksCm",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BenchNote",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BenchRackHeight",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BenchSafetyHeight",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SquatNote",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SquatRackHeight",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SquatRackPosition",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE n
                SET SquatRackHeight = p.SquatRackHeight,
                    SquatRackPosition = p.SquatRackPosition,
                    SquatNote = p.SquatNote,
                    BenchRackHeight = p.BenchRackHeight,
                    BenchSafetyHeight = p.BenchSafetyHeight,
                    BenchBlocksCm = p.BenchBlocksCm,
                    BenchNote = p.BenchNote
                FROM dbo.Nominations n
                JOIN dbo.Participations p ON p.ParticipationId = n.ParticipationId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BenchBlocksCm",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "BenchNote",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "BenchRackHeight",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "BenchSafetyHeight",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "SquatNote",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "SquatRackHeight",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "SquatRackPosition",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
