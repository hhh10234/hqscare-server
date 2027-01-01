using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddYieldOutlookToCropSeasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PreviousYieldKg",
                table: "CropSeasons",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "YieldOutlook",
                table: "CropSeasons",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CropSeasons_YieldOutlook",
                table: "CropSeasons",
                sql: "([YieldOutlook] IS NULL AND [PreviousYieldKg] IS NULL) OR ([YieldOutlook] IN ('Less', 'Same', 'More') AND [PreviousYieldKg] > 0 AND [ExpectedYieldKg] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CropSeasons_YieldOutlook",
                table: "CropSeasons");

            migrationBuilder.DropColumn(
                name: "PreviousYieldKg",
                table: "CropSeasons");

            migrationBuilder.DropColumn(
                name: "YieldOutlook",
                table: "CropSeasons");
        }
    }
}
