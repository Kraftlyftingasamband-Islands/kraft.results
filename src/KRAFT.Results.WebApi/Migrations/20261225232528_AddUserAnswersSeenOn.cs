using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddUserAnswersSeenOn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AnswersSeenOn",
                schema: "dbo",
                table: "Users",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "(sysutcdatetime())")
                .Annotation("Relational:DefaultConstraintName", "DF_Users_AnswersSeenOn");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnswersSeenOn",
                schema: "dbo",
                table: "Users")
                .Annotation("Relational:DefaultConstraintName", "DF_Users_AnswersSeenOn");
        }
    }
}
