using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetOperatorRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM Roles WHERE RoleName = 'MeetOperator')
                BEGIN
                    INSERT INTO Roles (RoleId, RoleName)
                    SELECT COALESCE(MAX(RoleId), 0) + 1, 'MeetOperator' FROM Roles;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM UserRoles WHERE RoleId IN (SELECT RoleId FROM Roles WHERE RoleName = 'MeetOperator');
                DELETE FROM Roles WHERE RoleName = 'MeetOperator';
                """);
        }
    }
}
