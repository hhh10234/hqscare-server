using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCareTaskPendingScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_Status", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_ExecutionMethod", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_TargetScope", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CHK_CareTasks_TargetScope", table: "CareTasks");
            migrationBuilder.DropIndex(name: "IX_CareTasks_ExecutionDate", table: "CareTasks");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "ExecutionDate",
                table: "CareTasks",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AlterColumn<string>(
                name: "ExecutionMethod",
                table: "CareTasks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldDefaultValue: "Personal");

            migrationBuilder.AlterColumn<string>(
                name: "TargetScope",
                table: "CareTasks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<bool>(
                name: "IsPlanGenerated",
                table: "CareTasks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(name: "IX_CareTasks_ExecutionDate", table: "CareTasks", column: "ExecutionDate");
            AddExecutionChecks(migrationBuilder, allowPendingScheduling: true);

            migrationBuilder.CreateIndex(
                name: "UX_CareTasks_PlanGeneratedOccurrence",
                table: "CareTasks",
                columns: new[] { "ExpectedCareId", "ExpectedCareOccurrenceNumber" },
                unique: true,
                filter: "[IsPlanGenerated] = 1 AND [ExpectedCareId] IS NOT NULL AND [ExpectedCareOccurrenceNumber] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_Status", table: "CareTasks",
                sql: "[Status] IN ('Scheduled', 'InProgress', 'Completed', 'Verified', 'Cancelled', 'PendingScheduling')");
            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_SchedulingDetails", table: "CareTasks",
                sql: "([Status] = 'PendingScheduling' AND [IsPlanGenerated] = 1 AND [ExecutionDate] IS NULL AND [ExecutionMethod] IS NULL AND [TargetScope] IS NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR ([Status] <> 'PendingScheduling' AND [ExecutionDate] IS NOT NULL AND [ExecutionMethod] IS NOT NULL AND [TargetScope] IS NOT NULL)");
            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_PlanGeneratedSource", table: "CareTasks",
                sql: "[IsPlanGenerated] = 0 OR ([TaskType] = 'RoutineCare' AND [CropSeasonId] IS NOT NULL AND [CropSeasonStageId] IS NOT NULL AND [ExpectedCareId] IS NOT NULL AND [ExpectedCareOccurrenceNumber] IS NOT NULL AND [ExpectedCareOccurrenceNumber] > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [CareTasks] WHERE [Status] = 'PendingScheduling') " +
                "THROW 51000, 'Pending care tasks must be resolved before restoring the previous schema.', 1;");

            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_Status", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_ExecutionMethod", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_TargetScope", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CHK_CareTasks_TargetScope", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_SchedulingDetails", table: "CareTasks");
            migrationBuilder.DropCheckConstraint(name: "CK_CareTasks_PlanGeneratedSource", table: "CareTasks");
            migrationBuilder.DropIndex(name: "IX_CareTasks_ExecutionDate", table: "CareTasks");
            migrationBuilder.DropIndex(name: "UX_CareTasks_PlanGeneratedOccurrence", table: "CareTasks");
            migrationBuilder.DropColumn(name: "IsPlanGenerated", table: "CareTasks");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "ExecutionDate",
                table: "CareTasks",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ExecutionMethod",
                table: "CareTasks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Personal",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "TargetScope",
                table: "CareTasks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(name: "IX_CareTasks_ExecutionDate", table: "CareTasks", column: "ExecutionDate");
            AddExecutionChecks(migrationBuilder, allowPendingScheduling: false);
            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_Status", table: "CareTasks",
                sql: "[Status] IN ('Scheduled', 'InProgress', 'Completed', 'Verified', 'Cancelled')");
        }

        private static void AddExecutionChecks(MigrationBuilder migrationBuilder, bool allowPendingScheduling)
        {
            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_ExecutionMethod", table: "CareTasks",
                sql: "[ExecutionMethod] IN ('Personal', 'Worker')");
            migrationBuilder.AddCheckConstraint(name: "CK_CareTasks_TargetScope", table: "CareTasks",
                sql: "[TargetScope] IN ('Zone', 'Row', 'Plant', 'SpecificPlants')");
            migrationBuilder.AddCheckConstraint(name: "CHK_CareTasks_TargetScope", table: "CareTasks",
                sql: (allowPendingScheduling ? "[Status] = 'PendingScheduling' OR " : string.Empty) +
                    "([TargetScope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                    "([TargetScope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                    "([TargetScope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL) OR " +
                    "([TargetScope] = 'SpecificPlants' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL)");
        }
    }
}
