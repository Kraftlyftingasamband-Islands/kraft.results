using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddNominations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Nominations",
                schema: "dbo",
                columns: table => new
                {
                    NominationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeetId = table.Column<int>(type: "int", nullable: false),
                    AthleteId = table.Column<int>(type: "int", nullable: false),
                    AgeCategoryId = table.Column<int>(type: "int", nullable: false),
                    WeightCategoryId = table.Column<int>(type: "int", nullable: false),
                    RegisteredOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RegisteredBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    WithdrawnOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WithdrawnBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Nominations", x => x.NominationId);
                    table.ForeignKey(
                        name: "FK_Nominations_AgeCategories",
                        column: x => x.AgeCategoryId,
                        principalSchema: "dbo",
                        principalTable: "AgeCategories",
                        principalColumn: "AgeCategoryId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Nominations_Athletes",
                        column: x => x.AthleteId,
                        principalSchema: "dbo",
                        principalTable: "Athletes",
                        principalColumn: "AthleteId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Nominations_Meets",
                        column: x => x.MeetId,
                        principalSchema: "dbo",
                        principalTable: "Meets",
                        principalColumn: "MeetId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Nominations_WeightCategories",
                        column: x => x.WeightCategoryId,
                        principalSchema: "dbo",
                        principalTable: "WeightCategories",
                        principalColumn: "WeightCategoryId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_AgeCategoryId",
                schema: "dbo",
                table: "Nominations",
                column: "AgeCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_AthleteId",
                schema: "dbo",
                table: "Nominations",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_MeetId_AthleteId_Active",
                schema: "dbo",
                table: "Nominations",
                columns: new[] { "MeetId", "AthleteId" },
                unique: true,
                filter: "[WithdrawnOn] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_WeightCategoryId",
                schema: "dbo",
                table: "Nominations",
                column: "WeightCategoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Nominations",
                schema: "dbo");
        }
    }
}
