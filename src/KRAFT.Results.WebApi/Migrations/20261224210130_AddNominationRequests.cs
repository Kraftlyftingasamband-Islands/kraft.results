using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddNominationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedBy",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedOn",
                schema: "dbo",
                table: "Nominations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeclineReason",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeclinedBy",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeclinedOn",
                schema: "dbo",
                table: "Nominations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedBy",
                schema: "dbo",
                table: "Nominations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequestedOn",
                schema: "dbo",
                table: "Nominations",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "ApprovedOn",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "DeclineReason",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "DeclinedBy",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "DeclinedOn",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "RequestedBy",
                schema: "dbo",
                table: "Nominations");

            migrationBuilder.DropColumn(
                name: "RequestedOn",
                schema: "dbo",
                table: "Nominations");
        }
    }
}
