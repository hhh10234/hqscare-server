using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCropSeasonCancellationStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CropSeasons_Status",
                table: "CropSeasons");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CropSeasons_Status",
                table: "CropSeasons",
                sql: "[Status] IN ('Active', 'Closed', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CropSeasons_Status",
                table: "CropSeasons");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CropSeasons_Status",
                table: "CropSeasons",
                sql: "[Status] IN ('Active', 'Closed')");
        }
    }
}
