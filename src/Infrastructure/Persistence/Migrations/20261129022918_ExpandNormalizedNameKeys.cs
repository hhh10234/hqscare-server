using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpandNormalizedNameKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "NormalizedNameKey",
                table: "Zones",
                type: "varbinary(1683)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "NormalizedNameKey",
                table: "Varieties",
                type: "varbinary(1683)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "NormalizedNameKey",
                table: "PlantingRows",
                type: "varbinary(1683)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "NormalizedNameKey",
                table: "MemberOrchards",
                type: "varbinary(1683)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "NormalizedNameKey",
                table: "FruitTypes",
                type: "varbinary(1683)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NormalizedNameKey",
                table: "Zones");

            migrationBuilder.DropColumn(
                name: "NormalizedNameKey",
                table: "Varieties");

            migrationBuilder.DropColumn(
                name: "NormalizedNameKey",
                table: "PlantingRows");

            migrationBuilder.DropColumn(
                name: "NormalizedNameKey",
                table: "MemberOrchards");

            migrationBuilder.DropColumn(
                name: "NormalizedNameKey",
                table: "FruitTypes");
        }
    }
}
