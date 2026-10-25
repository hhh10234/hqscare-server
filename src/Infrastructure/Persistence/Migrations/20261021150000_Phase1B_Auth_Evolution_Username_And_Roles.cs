using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase1B_Auth_Evolution_Username_And_Roles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Add column Username as nullable varchar(50)
            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "Users",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: true);

            // 2. Data Migration: Migrate Roles and Populate Username deterministically
            migrationBuilder.Sql(@"
UPDATE [Users] SET [Role] = 'CooperativeRepresentative' WHERE [Role] = 'Admin';
UPDATE [Users] SET [Role] = 'OrchardOwner' WHERE [Role] = 'Customer';

DECLARE @Id uniqueidentifier;
DECLARE @Email nvarchar(256);
DECLARE @BaseCandidate varchar(50);
DECLARE @Candidate varchar(50);
DECLARE @Counter int;
DECLARE @Len int;
DECLARE @i int;
DECLARE @Code int;
DECLARE @Cleaned varchar(50);
DECLARE @Prefix nvarchar(256);
DECLARE @AtPos int;

DECLARE @Assigned TABLE (Username varchar(50) PRIMARY KEY);

-- 1. Migrate Active Admins (Role = 'CooperativeRepresentative' AND IsDeleted = 0)
DECLARE admin_cursor CURSOR LOCAL FAST_FORWARD FOR
SELECT Id, Email
FROM [Users]
WHERE Role = 'CooperativeRepresentative' AND IsDeleted = 0
ORDER BY CreatedAt ASC, Id ASC;

OPEN admin_cursor;
FETCH NEXT FROM admin_cursor INTO @Id, @Email;

SET @Counter = 1;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @Counter = 1
        SET @Candidate = 'admin';
    ELSE
        SET @Candidate = 'admin_' + CAST(@Counter AS varchar(10));

    UPDATE [Users] SET Username = @Candidate WHERE Id = @Id;
    INSERT INTO @Assigned (Username) VALUES (@Candidate);

    SET @Counter = @Counter + 1;
    FETCH NEXT FROM admin_cursor INTO @Id, @Email;
END

CLOSE admin_cursor;
DEALLOCATE admin_cursor;

-- 2. Migrate Active Non-Admin Users (Role <> 'CooperativeRepresentative' AND IsDeleted = 0)
DECLARE active_user_cursor CURSOR LOCAL FAST_FORWARD FOR
SELECT Id, Email
FROM [Users]
WHERE Role <> 'CooperativeRepresentative' AND IsDeleted = 0
ORDER BY CreatedAt ASC, Id ASC;

OPEN active_user_cursor;
FETCH NEXT FROM active_user_cursor INTO @Id, @Email;

WHILE @@FETCH_STATUS = 0
BEGIN
    SET @AtPos = CHARINDEX('@', @Email);
    IF @AtPos > 1
        SET @Prefix = SUBSTRING(@Email, 1, @AtPos - 1);
    ELSE
        SET @Prefix = @Email;

    SET @Prefix = LOWER(LTRIM(RTRIM(@Prefix)));

    SET @Cleaned = '';
    SET @Len = LEN(@Prefix);
    SET @i = 1;
    WHILE @i <= @Len AND LEN(@Cleaned) < 50
    BEGIN
        SET @Code = UNICODE(SUBSTRING(@Prefix, @i, 1));
        IF (@Code >= 97 AND @Code <= 122)
            SET @Cleaned = @Cleaned + CHAR(@Code);
        ELSE IF (@Code >= 65 AND @Code <= 90)
            SET @Cleaned = @Cleaned + CHAR(@Code + 32);
        ELSE IF (@Code >= 48 AND @Code <= 57) OR @Code IN (95, 46, 45)
            SET @Cleaned = @Cleaned + CHAR(@Code);
        ELSE
            SET @Cleaned = @Cleaned + '_';
        SET @i = @i + 1;
    END

    -- Pad with 'usr_' if shorter than 3 characters
    IF LEN(@Cleaned) < 3
        SET @Cleaned = 'usr_' + @Cleaned;

    -- Trim to max 35 characters
    IF LEN(@Cleaned) > 35
        SET @Cleaned = SUBSTRING(@Cleaned, 1, 35);

    -- Avoid admin namespace: if prefix is 'admin' or starts with 'admin_'
    IF @Cleaned = 'admin' OR @Cleaned LIKE 'admin[_]%'
    BEGIN
        SET @Cleaned = 'user_' + @Cleaned;
        IF LEN(@Cleaned) > 35
            SET @Cleaned = SUBSTRING(@Cleaned, 1, 35);
    END

    SET @BaseCandidate = @Cleaned;
    SET @Candidate = @BaseCandidate;
    SET @Counter = 2;

    WHILE EXISTS (SELECT 1 FROM @Assigned WHERE Username = @Candidate)
       OR @Candidate = 'admin'
       OR @Candidate LIKE 'admin[_]%'
    BEGIN
        SET @Candidate = SUBSTRING(@BaseCandidate, 1, 35) + '_' + CAST(@Counter AS varchar(10));
        SET @Counter = @Counter + 1;
    END

    UPDATE [Users] SET Username = @Candidate WHERE Id = @Id;
    INSERT INTO @Assigned (Username) VALUES (@Candidate);

    FETCH NEXT FROM active_user_cursor INTO @Id, @Email;
END

CLOSE active_user_cursor;
DEALLOCATE active_user_cursor;

-- 3. Migrate Soft-Deleted Users (IsDeleted = 1)
DECLARE deleted_user_cursor CURSOR LOCAL FAST_FORWARD FOR
SELECT Id, Email
FROM [Users]
WHERE IsDeleted = 1
ORDER BY CreatedAt ASC, Id ASC;

OPEN deleted_user_cursor;
FETCH NEXT FROM deleted_user_cursor INTO @Id, @Email;

WHILE @@FETCH_STATUS = 0
BEGIN
    SET @AtPos = CHARINDEX('@', @Email);
    IF @AtPos > 1
        SET @Prefix = SUBSTRING(@Email, 1, @AtPos - 1);
    ELSE
        SET @Prefix = @Email;

    SET @Prefix = LOWER(LTRIM(RTRIM(@Prefix)));

    SET @Cleaned = '';
    SET @Len = LEN(@Prefix);
    SET @i = 1;
    WHILE @i <= @Len AND LEN(@Cleaned) < 50
    BEGIN
        SET @Code = UNICODE(SUBSTRING(@Prefix, @i, 1));
        IF (@Code >= 97 AND @Code <= 122)
            SET @Cleaned = @Cleaned + CHAR(@Code);
        ELSE IF (@Code >= 65 AND @Code <= 90)
            SET @Cleaned = @Cleaned + CHAR(@Code + 32);
        ELSE IF (@Code >= 48 AND @Code <= 57) OR @Code IN (95, 46, 45)
            SET @Cleaned = @Cleaned + CHAR(@Code);
        ELSE
            SET @Cleaned = @Cleaned + '_';
        SET @i = @i + 1;
    END

    IF LEN(@Cleaned) > 30
        SET @Cleaned = SUBSTRING(@Cleaned, 1, 30);

    -- Format: 'del_' + CleanedPrefix(max 30) + '_' + 8hex
    -- Total max length: 4 + 30 + 1 + 8 = 43 characters
    SET @Candidate = 'del_' + @Cleaned + '_' + LOWER(SUBSTRING(REPLACE(CAST(@Id AS varchar(36)), '-', ''), 1, 8));

    UPDATE [Users] SET Username = @Candidate WHERE Id = @Id;

    FETCH NEXT FROM deleted_user_cursor INTO @Id, @Email;
END

CLOSE deleted_user_cursor;
DEALLOCATE deleted_user_cursor;
");

            // 3. Alter column Username to NOT NULL
            migrationBuilder.AlterColumn<string>(
                name: "Username",
                table: "Users",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(50)",
                oldUnicode: false,
                oldMaxLength: 50,
                oldNullable: true);

            // 4. Create filtered unique index on Username
            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Username",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "Users");

            migrationBuilder.Sql(@"
UPDATE [Users] SET [Role] = 'Admin' WHERE [Role] = 'CooperativeRepresentative';
UPDATE [Users] SET [Role] = 'Customer' WHERE [Role] = 'OrchardOwner';
");
        }
    }
}
