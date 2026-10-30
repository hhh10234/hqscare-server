using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCareTaskTargetScopeCheckConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CHK_CareTasks_TargetScope",
                table: "CareTasks",
                sql: "([TargetScope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR ([TargetScope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR ([TargetScope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL) OR ([TargetScope] = 'SpecificPlants' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CHK_CareTasks_TargetScope",
                table: "CareTasks");
        }
    }
}
