using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class RunAPlatformLive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BarReadyAt",
                schema: "dbo",
                table: "Platforms",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastActionAt",
                schema: "dbo",
                table: "Platforms",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LiftStartedAt",
                schema: "dbo",
                table: "Platforms",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "LockedDiscipline",
                schema: "dbo",
                table: "Platforms",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LockedParticipationId",
                schema: "dbo",
                table: "Platforms",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "LockedRound",
                schema: "dbo",
                table: "Platforms",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "dbo",
                table: "Platforms",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<DateTime>(
                name: "JudgedAt",
                schema: "dbo",
                table: "Attempts",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BarReadyAt",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "LastActionAt",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "LiftStartedAt",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "LockedDiscipline",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "LockedParticipationId",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "LockedRound",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "JudgedAt",
                schema: "dbo",
                table: "Attempts");
        }
    }
}
