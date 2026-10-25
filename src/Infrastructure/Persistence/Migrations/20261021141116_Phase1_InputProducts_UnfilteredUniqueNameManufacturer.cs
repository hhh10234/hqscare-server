using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase1_InputProducts_UnfilteredUniqueNameManufacturer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_InputProducts_Name_Manufacturer",
                table: "InputProducts");

            migrationBuilder.CreateIndex(
                name: "UQ_InputProducts_Name_Manufacturer",
                table: "InputProducts",
                columns: new[] { "ProductName", "Manufacturer" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_InputProducts_Name_Manufacturer",
                table: "InputProducts");

            migrationBuilder.CreateIndex(
                name: "UQ_InputProducts_Name_Manufacturer",
                table: "InputProducts",
                columns: new[] { "ProductName", "Manufacturer" },
                unique: true,
                filter: "[Manufacturer] IS NOT NULL");
        }
    }
}
