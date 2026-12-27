using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupTimesAndSchedulePublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SchedulePublishedAt",
                schema: "dbo",
                table: "Meets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ScheduleUpdatedAt",
                schema: "dbo",
                table: "Meets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EquipmentCheckFrom",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EquipmentCheckTo",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartsAt",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WeighInFrom",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WeighInTo",
                schema: "dbo",
                table: "LiftingGroups",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SchedulePublishedAt",
                schema: "dbo",
                table: "Meets");

            migrationBuilder.DropColumn(
                name: "ScheduleUpdatedAt",
                schema: "dbo",
                table: "Meets");

            migrationBuilder.DropColumn(
                name: "EquipmentCheckFrom",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "EquipmentCheckTo",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "StartsAt",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "WeighInFrom",
                schema: "dbo",
                table: "LiftingGroups");

            migrationBuilder.DropColumn(
                name: "WeighInTo",
                schema: "dbo",
                table: "LiftingGroups");
        }
    }
}
