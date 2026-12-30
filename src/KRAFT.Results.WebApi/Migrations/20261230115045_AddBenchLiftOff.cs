using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddBenchLiftOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BenchLiftOff",
                schema: "dbo",
                table: "Participations",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "BenchLiftOff",
                schema: "dbo",
                table: "Nominations",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BenchLiftOff",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "BenchLiftOff",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
