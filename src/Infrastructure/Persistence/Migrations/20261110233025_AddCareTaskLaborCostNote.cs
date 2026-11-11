using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCareTaskLaborCostNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LaborCostNote",
                table: "CareTasks",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LaborCostNote",
                table: "CareTasks");
        }
    }
}
