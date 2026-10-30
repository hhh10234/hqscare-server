using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskResourceReservedQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ReservedQuantity",
                table: "TaskResources",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TaskResources_ReservedQuantity_Range",
                table: "TaskResources",
                sql: "[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [PlannedQuantity]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TaskResources_ReservedQuantity_Range",
                table: "TaskResources");

            migrationBuilder.DropColumn(
                name: "ReservedQuantity",
                table: "TaskResources");
        }
    }
}
