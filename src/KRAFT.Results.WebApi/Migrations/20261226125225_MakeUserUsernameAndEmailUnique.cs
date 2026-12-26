using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class MakeUserUsernameAndEmailUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A blank email counts as no email, so it does not take part in the email index.
            // Within each group sharing an email (compared under the case-insensitive collation), the lowest UserId keeps it.
            migrationBuilder.Sql(
                """
                UPDATE dbo.Users SET Email = NULL WHERE LTRIM(RTRIM(Email)) = N'';

                WITH Ranked AS (
                    SELECT Email, ROW_NUMBER() OVER (PARTITION BY Email ORDER BY UserId) AS EmailRank
                    FROM dbo.Users
                    WHERE Email IS NOT NULL)
                UPDATE Ranked SET Email = NULL WHERE EmailRank > 1;
                """);

            // Within each group sharing a username, the lowest UserId keeps it. Each other user, in UserId order,
            // takes the first free number N >= 2 appended to its username, the username cut to fit beside the number.
            migrationBuilder.Sql(
                """
                DECLARE @Renames TABLE (Seq int IDENTITY(1, 1) PRIMARY KEY, UserId int NOT NULL, BaseUsername nvarchar(50) NOT NULL);

                INSERT INTO @Renames (UserId, BaseUsername)
                SELECT Ranked.UserId, Ranked.Username
                FROM (
                    SELECT u.UserId,
                        u.Username,
                        ROW_NUMBER() OVER (PARTITION BY u.Username ORDER BY u.UserId) AS UsernameRank
                    FROM dbo.Users u) AS Ranked
                WHERE Ranked.UsernameRank > 1
                ORDER BY Ranked.UserId;

                DECLARE @Seq int = 1;
                DECLARE @Count int = (SELECT COUNT(*) FROM @Renames);
                DECLARE @UserId int;
                DECLARE @BaseUsername nvarchar(50);
                DECLARE @Number int;
                DECLARE @Suffix nvarchar(11);
                DECLARE @Candidate nvarchar(50);

                WHILE @Seq <= @Count
                BEGIN
                    SELECT @UserId = UserId, @BaseUsername = BaseUsername FROM @Renames WHERE Seq = @Seq;
                    SET @Number = 2;

                    WHILE 1 = 1
                    BEGIN
                        SET @Suffix = CAST(@Number AS nvarchar(11));
                        SET @Candidate = @BaseUsername;

                        IF DATALENGTH(@Candidate) / 2 > 50 - LEN(@Suffix)
                        BEGIN
                            SET @Candidate = LEFT(@Candidate, 50 - LEN(@Suffix));
                        END

                        SET @Candidate = @Candidate + @Suffix;

                        IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Username = @Candidate)
                        BEGIN
                            BREAK;
                        END

                        SET @Number = @Number + 1;
                    END

                    UPDATE dbo.Users SET Username = @Candidate WHERE UserId = @UserId;
                    SET @Seq = @Seq + 1;
                END
                """);

            // SQL Server refuses to drop an index that enforces a foreign key, and foreign keys to Users created
            // after the old UserId index use it. Each such key is dropped and added again as it was, so it binds to
            // the primary key. A key that was untrusted or disabled stays so, as legacy rows may not satisfy it.
            migrationBuilder.Sql(
                """
                DECLARE @IndexId int = (
                    SELECT index_id FROM sys.indexes
                    WHERE object_id = OBJECT_ID(N'dbo.Users') AND name = N'IX_Users_UsernameUnique');

                DECLARE @DropKeys nvarchar(max);
                DECLARE @AddKeys nvarchar(max);

                SELECT
                    @DropKeys = STRING_AGG(CAST(
                        N'ALTER TABLE ' + Keys.TableName + N' DROP CONSTRAINT ' + Keys.KeyName + N';' AS nvarchar(max)), N' '),
                    @AddKeys = STRING_AGG(CAST(
                        N'ALTER TABLE ' + Keys.TableName
                        + CASE WHEN Keys.IsNotTrusted = 1 THEN N' WITH NOCHECK' ELSE N' WITH CHECK' END
                        + N' ADD CONSTRAINT ' + Keys.KeyName
                        + N' FOREIGN KEY (' + Keys.KeyColumns + N') REFERENCES [dbo].[Users] (' + Keys.ReferencedColumns + N')'
                        + N' ON DELETE ' + Keys.OnDelete + N' ON UPDATE ' + Keys.OnUpdate + N';'
                        + CASE WHEN Keys.IsDisabled = 1
                            THEN N' ALTER TABLE ' + Keys.TableName + N' NOCHECK CONSTRAINT ' + Keys.KeyName + N';'
                            ELSE N'' END AS nvarchar(max)), N' ')
                FROM (
                    SELECT
                        (QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)) COLLATE DATABASE_DEFAULT AS TableName,
                        QUOTENAME(fk.name) COLLATE DATABASE_DEFAULT AS KeyName,
                        fk.is_not_trusted AS IsNotTrusted,
                        fk.is_disabled AS IsDisabled,
                        REPLACE(fk.delete_referential_action_desc, N'_', N' ') COLLATE DATABASE_DEFAULT AS OnDelete,
                        REPLACE(fk.update_referential_action_desc, N'_', N' ') COLLATE DATABASE_DEFAULT AS OnUpdate,
                        (SELECT STRING_AGG(QUOTENAME(c.name) COLLATE DATABASE_DEFAULT, N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id)
                            FROM sys.foreign_key_columns fkc
                            JOIN sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
                            WHERE fkc.constraint_object_id = fk.object_id) AS KeyColumns,
                        (SELECT STRING_AGG(QUOTENAME(c.name) COLLATE DATABASE_DEFAULT, N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id)
                            FROM sys.foreign_key_columns fkc
                            JOIN sys.columns c ON c.object_id = fkc.referenced_object_id AND c.column_id = fkc.referenced_column_id
                            WHERE fkc.constraint_object_id = fk.object_id) AS ReferencedColumns
                    FROM sys.foreign_keys fk
                    JOIN sys.tables t ON t.object_id = fk.parent_object_id
                    WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.Users') AND fk.key_index_id = @IndexId) AS Keys;

                IF @DropKeys IS NOT NULL
                BEGIN
                    EXEC sp_executesql @DropKeys;
                END

                DROP INDEX [IX_Users_UsernameUnique] ON [dbo].[Users];

                IF @AddKeys IS NOT NULL
                BEGIN
                    EXEC sp_executesql @AddKeys;
                END
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email_Unique",
                schema: "dbo",
                table: "Users",
                column: "Email",
                unique: true,
                filter: "[Email] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Username_Unique",
                schema: "dbo",
                table: "Users",
                column: "Username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The renamed usernames and cleared emails stay: the old duplicates cannot be told apart to restore them.
            migrationBuilder.DropIndex(
                name: "IX_Users_Email_Unique",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_Username_Unique",
                schema: "dbo",
                table: "Users");

            migrationBuilder.CreateIndex(
                name: "IX_Users_UsernameUnique",
                schema: "dbo",
                table: "Users",
                column: "UserId",
                unique: true);
        }
    }
}
