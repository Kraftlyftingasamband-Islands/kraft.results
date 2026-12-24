using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddAthleteKennitala : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kennitala",
                schema: "dbo",
                table: "Athletes",
                type: "char(10)",
                unicode: false,
                fixedLength: true,
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Athletes_Kennitala_Unique",
                schema: "dbo",
                table: "Athletes",
                column: "Kennitala",
                unique: true,
                filter: "[Kennitala] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Athletes_Kennitala_Unique",
                schema: "dbo",
                table: "Athletes");

            migrationBuilder.DropColumn(
                name: "Kennitala",
                schema: "dbo",
                table: "Athletes");
        }
    }
}
