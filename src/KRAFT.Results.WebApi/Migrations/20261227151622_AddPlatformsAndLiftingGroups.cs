using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformsAndLiftingGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LiftingGroupId",
                schema: "dbo",
                table: "Participations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LiftingGroupId",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LotNo",
                schema: "dbo",
                table: "Nominations",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Platforms",
                schema: "dbo",
                columns: table => new
                {
                    PlatformId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeetId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Platforms", x => x.PlatformId);
                    table.ForeignKey(
                        name: "FK_Platforms_Meets",
                        column: x => x.MeetId,
                        principalSchema: "dbo",
                        principalTable: "Meets",
                        principalColumn: "MeetId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LiftingGroups",
                schema: "dbo",
                columns: table => new
                {
                    LiftingGroupId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeetId = table.Column<int>(type: "int", nullable: false),
                    PlatformId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    DayPart = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiftingGroups", x => x.LiftingGroupId);
                    table.ForeignKey(
                        name: "FK_LiftingGroups_Meets",
                        column: x => x.MeetId,
                        principalSchema: "dbo",
                        principalTable: "Meets",
                        principalColumn: "MeetId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LiftingGroups_Platforms",
                        column: x => x.PlatformId,
                        principalSchema: "dbo",
                        principalTable: "Platforms",
                        principalColumn: "PlatformId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Participations_LiftingGroupId",
                schema: "dbo",
                table: "Participations",
                column: "LiftingGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_LiftingGroupId",
                schema: "dbo",
                table: "Nominations",
                column: "LiftingGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_Nominations_MeetId_LotNo_Active",
                schema: "dbo",
                table: "Nominations",
                columns: new[] { "MeetId", "LotNo" },
                unique: true,
                filter: "[LotNo] IS NOT NULL AND [WithdrawnOn] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LiftingGroups_MeetId",
                schema: "dbo",
                table: "LiftingGroups",
                column: "MeetId");

            migrationBuilder.CreateIndex(
                name: "IX_LiftingGroups_PlatformId",
                schema: "dbo",
                table: "LiftingGroups",
                column: "PlatformId");

            migrationBuilder.CreateIndex(
                name: "IX_Platforms_MeetId",
                schema: "dbo",
                table: "Platforms",
                column: "MeetId");

            migrationBuilder.AddForeignKey(
                name: "FK_Nominations_LiftingGroups",
                schema: "dbo",
                table: "Nominations",
                column: "LiftingGroupId",
                principalSchema: "dbo",
                principalTable: "LiftingGroups",
                principalColumn: "LiftingGroupId");

            migrationBuilder.AddForeignKey(
                name: "FK_Participations_LiftingGroups",
                schema: "dbo",
                table: "Participations",
                column: "LiftingGroupId",
                principalSchema: "dbo",
                principalTable: "LiftingGroups",
                principalColumn: "LiftingGroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Nominations_LiftingGroups",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropForeignKey(
                name: "FK_Participations_LiftingGroups",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropTable(
                name: "LiftingGroups",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Platforms",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Participations_LiftingGroupId",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropIndex(
                name: "IX_Nominations_LiftingGroupId",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropIndex(
                name: "IX_Nominations_MeetId_LotNo_Active",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "LiftingGroupId",
                schema: "dbo",
                table: "Participations");

            migrationBuilder.DropColumn(
                name: "LiftingGroupId",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "LotNo",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
