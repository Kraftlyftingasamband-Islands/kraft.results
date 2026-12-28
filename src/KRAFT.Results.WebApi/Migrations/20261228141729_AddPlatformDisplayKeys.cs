using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformDisplayKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DisplayKey",
                schema: "dbo",
                table: "Platforms",
                type: "varchar(43)",
                unicode: false,
                maxLength: 43,
                nullable: false,
                defaultValue: "");

            // Each existing platform gets its own key: Base64Url of 32 random bytes, as PlatformDisplayKey.Generate.
            migrationBuilder.Sql("""
                DECLARE @id int = (SELECT MIN(PlatformId) FROM dbo.Platforms);
                WHILE @id IS NOT NULL
                BEGIN
                    DECLARE @bytes varbinary(32) = CRYPT_GEN_RANDOM(32);
                    UPDATE dbo.Platforms
                    SET DisplayKey = REPLACE(REPLACE(REPLACE(
                        CAST(N'' AS xml).value('xs:base64Binary(sql:variable("@bytes"))', 'varchar(64)'),
                        '+', '-'), '/', '_'), '=', '')
                    WHERE PlatformId = @id;
                    SET @id = (SELECT MIN(PlatformId) FROM dbo.Platforms WHERE PlatformId > @id);
                END
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Platforms_DisplayKey",
                schema: "dbo",
                table: "Platforms",
                column: "DisplayKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Platforms_DisplayKey",
                schema: "dbo",
                table: "Platforms");

            migrationBuilder.DropColumn(
                name: "DisplayKey",
                schema: "dbo",
                table: "Platforms");
        }
    }
}
