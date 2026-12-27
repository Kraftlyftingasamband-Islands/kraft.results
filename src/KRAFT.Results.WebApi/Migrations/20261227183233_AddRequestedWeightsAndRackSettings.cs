using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddRequestedWeightsAndRackSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BenchBlocksCm",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BenchNote",
                schema: "dbo",
                table: "Participations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BenchRackHeight",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BenchSafetyHeight",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SquatNote",
                schema: "dbo",
                table: "Participations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SquatRackHeight",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SquatRackPosition",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RequestedWeights",
                schema: "dbo",
                columns: table => new
                {
                    RequestedWeightId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ParticipationId = table.Column<int>(type: "int", nullable: false),
                    DisciplineId = table.Column<byte>(type: "tinyint", nullable: false),
                    Round = table.Column<short>(type: "smallint", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime", nullable: false),
                    ModifiedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestedWeights", x => x.RequestedWeightId);
                    table.ForeignKey(
                        name: "FK_RequestedWeights_Participations",
                        column: x => x.ParticipationId,
                        principalSchema: "dbo",
                        principalTable: "Participations",
                        principalColumn: "ParticipationId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RequestedWeights_ParticipationId_DisciplineId_Round",
                schema: "dbo",
                table: "RequestedWeights",
                columns: new[] { "ParticipationId", "DisciplineId", "Round" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RequestedWeights",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "BenchBlocksCm",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "BenchNote",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "BenchRackHeight",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "BenchSafetyHeight",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "SquatNote",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "SquatRackHeight",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "SquatRackPosition",
                schema: "dbo",
                table: "Participations");
        }
    }
}
