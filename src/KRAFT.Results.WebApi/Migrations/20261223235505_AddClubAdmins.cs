using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddClubAdmins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClubAdmins",
                schema: "dbo",
                columns: table => new
                {
                    ClubAdminId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    Username = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ClubId = table.Column<int>(type: "int", nullable: false),
                    AppointedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AppointedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EndedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClubAdmins", x => x.ClubAdminId);
                    table.ForeignKey(
                        name: "FK_ClubAdmins_Teams",
                        column: x => x.ClubId,
                        principalSchema: "dbo",
                        principalTable: "Teams",
                        principalColumn: "TeamId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClubAdmins_Users",
                        column: x => x.UserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClubAdmins_ClubId",
                schema: "dbo",
                table: "ClubAdmins",
                column: "ClubId");

            migrationBuilder.CreateIndex(
                name: "IX_ClubAdmins_UserId_Active",
                schema: "dbo",
                table: "ClubAdmins",
                column: "UserId",
                unique: true,
                filter: "[EndedOn] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClubAdmins",
                schema: "dbo");
        }
    }
}
