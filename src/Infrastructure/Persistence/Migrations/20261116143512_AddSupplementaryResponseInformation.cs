using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplementaryResponseInformation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ResponseInformation",
                table: "SupplementaryRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "N/A - Migrated Baseline");

            // The marker records migration provenance, never a default for future business inserts.
            migrationBuilder.Sql("""
                DECLARE @constraintName sysname;
                SELECT @constraintName = dc.name
                FROM sys.default_constraints AS dc
                INNER JOIN sys.columns AS c
                    ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
                WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[SupplementaryRequests]')
                    AND c.name = N'ResponseInformation';
                IF @constraintName IS NOT NULL
                BEGIN
                    DECLARE @dropDefaultSql nvarchar(max) =
                        N'ALTER TABLE [dbo].[SupplementaryRequests] DROP CONSTRAINT ' + QUOTENAME(@constraintName);
                    EXEC sys.sp_executesql @dropDefaultSql;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Downgrading persisted supplementary response information is not supported. Use an approved forward migration or restore procedure.");
        }
    }
}
