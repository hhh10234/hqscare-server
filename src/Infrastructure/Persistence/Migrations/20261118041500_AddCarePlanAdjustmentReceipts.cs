using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCarePlanAdjustmentReceipts : Migration
    {
        private static readonly string[] _pendingTargetIndexColumns =
        [
            "TargetCropSeasonStageId",
            "CareActionId",
            "EffectiveDate"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [CarePlanAdjustments])
                BEGIN
                    THROW 51000, 'Fail-closed migration aborted: existing CarePlanAdjustments rows require an approved reconciliation manifest before applying UC-049 receipt schema.', 1;
                END
                """);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AnchorVerifiedDate",
                table: "CarePlanAdjustments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AppliedAt",
                table: "CarePlanAdjustments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AppliedExpectedDate",
                table: "CarePlanAdjustments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "CarePlanAdjustments",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SYSDATETIMEOFFSET()");

            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "CarePlanAdjustments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailureCount",
                table: "CarePlanAdjustments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NewOneTimeDate",
                table: "CarePlanAdjustments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "CarePlanAdjustments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "CarePlanAdjustments",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<Guid>(
                name: "TargetCropSeasonStageId",
                table: "CarePlanAdjustments",
                type: "uniqueidentifier",
                nullable: false);

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_TargetCropSeasonStageId",
                table: "CarePlanAdjustments",
                column: "TargetCropSeasonStageId");

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_Target_Pending",
                table: "CarePlanAdjustments",
                columns: _pendingTargetIndexColumns,
                filter: "[Status] = 'Pending'");

            migrationBuilder.AddForeignKey(
                name: "FK_CarePlanAdjustments_CropSeasonStages_TargetCropSeasonStageId",
                table: "CarePlanAdjustments",
                column: "TargetCropSeasonStageId",
                principalTable: "CropSeasonStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarePlanAdjustments_ActionPayload",
                table: "CarePlanAdjustments",
                sql: "([NewCycleIntervalDays] IS NOT NULL AND [NewOneTimeDate] IS NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NOT NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarePlanAdjustments_AppliedIntegrity",
                table: "CarePlanAdjustments",
                sql: "([Status] != 'Applied') OR ([AppliedAt] IS NOT NULL AND [AppliedExpectedDate] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarePlanAdjustments_Status",
                table: "CarePlanAdjustments",
                sql: "[Status] IN ('Pending', 'Applied', 'Superseded', 'Failed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CarePlanAdjustments_ActionPayload",
                table: "CarePlanAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarePlanAdjustments_AppliedIntegrity",
                table: "CarePlanAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarePlanAdjustments_Status",
                table: "CarePlanAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_CarePlanAdjustments_CropSeasonStages_TargetCropSeasonStageId",
                table: "CarePlanAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_CarePlanAdjustments_Target_Pending",
                table: "CarePlanAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_CarePlanAdjustments_TargetCropSeasonStageId",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "AnchorVerifiedDate",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "AppliedAt",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "AppliedExpectedDate",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "FailureCount",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "NewOneTimeDate",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "TargetCropSeasonStageId",
                table: "CarePlanAdjustments");
        }
    }
}
