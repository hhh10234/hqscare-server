using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryInformation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryInformation",
                table: "DeliveryLots",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "N/A - Migrated Baseline");

            // Legacy provenance is not a valid implicit value for new delivery records.
            migrationBuilder.Sql("""
                DECLARE @constraintName sysname;
                SELECT @constraintName = dc.name
                FROM sys.default_constraints AS dc
                INNER JOIN sys.columns AS c
                    ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
                WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[DeliveryLots]')
                    AND c.name = N'DeliveryInformation';
                IF @constraintName IS NOT NULL
                BEGIN
                    DECLARE @dropDefaultSql nvarchar(max) =
                        N'ALTER TABLE [dbo].[DeliveryLots] DROP CONSTRAINT ' + QUOTENAME(@constraintName);
                    EXEC sys.sp_executesql @dropDefaultSql;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Downgrading persisted delivery information is not supported. Use an approved forward migration or restore procedure.");
        }
    }
}
