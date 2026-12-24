using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddClubHistoryStampsAndClubMark : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChangedBy",
                schema: "dbo",
                table: "ClubHistory",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ChangedOn",
                schema: "dbo",
                table: "ClubHistory",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedBy",
                schema: "dbo",
                table: "ClubHistory",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedOn",
                schema: "dbo",
                table: "ClubHistory",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EnteredByClubBy",
                schema: "dbo",
                table: "ClubHistory",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EnteredByClubOn",
                schema: "dbo",
                table: "ClubHistory",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EnteredByClubPreviousStartDate",
                schema: "dbo",
                table: "ClubHistory",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChangedBy",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "ChangedOn",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "CreatedOn",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "EnteredByClubBy",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "EnteredByClubOn",
                schema: "dbo",
                table: "ClubHistory");

            migrationBuilder.DropColumn(
                name: "EnteredByClubPreviousStartDate",
                schema: "dbo",
                table: "ClubHistory");
        }
    }
}
