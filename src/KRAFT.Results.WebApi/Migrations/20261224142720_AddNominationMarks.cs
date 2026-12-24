using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddNominationMarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasBoardExemption",
                schema: "dbo",
                table: "Nominations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RegisteredAfterDeadline",
                schema: "dbo",
                table: "Nominations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RemovalReason",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasBoardExemption",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "RegisteredAfterDeadline",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "RemovalReason",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
