using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCooperativeVietGapProtocolGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CareActions_InventoryItems_DefaultInventoryItemId",
                table: "CareActions");

            migrationBuilder.DropForeignKey(
                name: "FK_VarietyLifecycles_MemberOrchards_MemberOrchardId",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "IX_VarietyLifecycles_MemberOrchardId",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "IX_VarietyLifecycles_VarietyId",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "UQ_Current_VarietyLifecycle_Orchard_Variety",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "UQ_VarietyLifecycle_Orchard_Variety_Version",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "MemberOrchardId",
                table: "VarietyLifecycles");

            migrationBuilder.Sql("""
                IF COL_LENGTH('CareActions', 'DefaultInventoryItemId') IS NOT NULL
                BEGIN
                    UPDATE ca
                    SET ca.[DefaultInventoryItemId] = ii.[InputProductId]
                    FROM [CareActions] ca
                    LEFT JOIN [InventoryItems] ii ON ii.[Id] = ca.[DefaultInventoryItemId]
                    WHERE ca.[DefaultInventoryItemId] IS NOT NULL;
                END
                """);

            migrationBuilder.RenameColumn(
                name: "DefaultInventoryItemId",
                table: "CareActions",
                newName: "DefaultInputProductId");

            migrationBuilder.RenameIndex(
                name: "IX_CareActions_DefaultInventoryItemId",
                table: "CareActions",
                newName: "IX_CareActions_DefaultInputProductId");

            migrationBuilder.AlterColumn<bool>(
                name: "IsCurrent",
                table: "VarietyLifecycles",
                type: "bit",
                nullable: false,
                defaultValue: false,
                oldClrType: typeof(bool),
                oldType: "bit",
                oldDefaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAt",
                table: "VarietyLifecycles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedByUserId",
                table: "VarietyLifecycles",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApproverCredentialRef",
                table: "VarietyLifecycles",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApproverFullName",
                table: "VarietyLifecycles",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApproverTechnicalTitle",
                table: "VarietyLifecycles",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChangeSummary",
                table: "VarietyLifecycles",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtocolCode",
                table: "VarietyLifecycles",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ProtocolName",
                table: "VarietyLifecycles",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ScopeType",
                table: "VarietyLifecycles",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: false,
                defaultValue: "AllVarietyOrchards");

            migrationBuilder.AddColumn<string>(
                name: "StandardCode",
                table: "VarietyLifecycles",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: false,
                defaultValue: "TCVN 11892-1:2017");

            migrationBuilder.AddColumn<string>(
                name: "StandardVersion",
                table: "VarietyLifecycles",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: false,
                defaultValue: "2017");

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "VarietyLifecycles",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Draft");

            migrationBuilder.AddColumn<string>(
                name: "TechnicalReference",
                table: "VarietyLifecycles",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "SeasonalStages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExpectedDurationDays",
                table: "SeasonalStages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransitionCriteria",
                table: "SeasonalStages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VietGapClauseRef",
                table: "SeasonalStages",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProtocolAdoptionId",
                table: "SeasonalCarePlans",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VarietyLifecycleId",
                table: "SeasonalCarePlans",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "LifecycleStages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VietGapClauseRef",
                table: "LifecycleStages",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreHarvestIntervalDays",
                table: "InputProducts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReEntryIntervalHours",
                table: "InputProducts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationCode",
                table: "InputProducts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UsageRestrictionNote",
                table: "InputProducts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VietGapPermittedStatus",
                table: "InputProducts",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Permitted");

            migrationBuilder.AddColumn<bool>(
                name: "HasPhiWarning",
                table: "HarvestRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PhiWarningDetails",
                table: "HarvestRecords",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssignedOwnerUserId",
                table: "ExpectedCares",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComplianceStatus",
                table: "ExpectedCares",
                type: "varchar(25)",
                unicode: false,
                maxLength: 25,
                nullable: false,
                defaultValue: "Planned");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueWindowEnd",
                table: "ExpectedCares",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueWindowStart",
                table: "ExpectedCares",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "EnforcementLevel",
                table: "ExpectedCares",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Mandatory");

            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "CarePlanAdjustments",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: false,
                defaultValue: "AutoApproved");

            migrationBuilder.AddColumn<string>(
                name: "BaselineRuleSnapshot",
                table: "CarePlanAdjustments",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "DeviationClassification",
                table: "CarePlanAdjustments",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: false,
                defaultValue: "WithinTolerance");

            migrationBuilder.AddColumn<string>(
                name: "ReviewDecisionNote",
                table: "CarePlanAdjustments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "CarePlanAdjustments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedByUserId",
                table: "CarePlanAdjustments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewerCredentialRef",
                table: "CarePlanAdjustments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AllowedToleranceDays",
                table: "CareActions",
                type: "int",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<string>(
                name: "EnforcementLevel",
                table: "CareActions",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Mandatory");

            migrationBuilder.AddColumn<int>(
                name: "PreHarvestCutoffDays",
                table: "CareActions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecommendedDosage",
                table: "CareActions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VietGapCriterionCode",
                table: "CareActions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProtocolAdoptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyLifecycleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdoptionStatus = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "PendingAcknowledgment"),
                    AssignedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AcknowledgedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AcknowledgedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FirstAppliedCropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProtocolAdoptions", x => x.Id);
                    table.CheckConstraint("CK_ProtocolAdoptions_AdoptionStatus", "[AdoptionStatus] IN ('PendingAcknowledgment', 'Adopted', 'Superseded')");
                    table.ForeignKey(
                        name: "FK_ProtocolAdoptions_CropSeasons_FirstAppliedCropSeasonId",
                        column: x => x.FirstAppliedCropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProtocolAdoptions_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProtocolAdoptions_Users_AcknowledgedByUserId",
                        column: x => x.AcknowledgedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProtocolAdoptions_VarietyLifecycles_VarietyLifecycleId",
                        column: x => x.VarietyLifecycleId,
                        principalTable: "VarietyLifecycles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                ;WITH Ranked AS (
                    SELECT
                        [Id],
                        [VarietyId],
                        [IsCurrent],
                        ROW_NUMBER() OVER (
                            PARTITION BY [VarietyId]
                            ORDER BY CASE WHEN [IsCurrent] = 1 THEN 0 ELSE 1 END, [EffectiveDate] ASC, [Id] ASC
                        ) AS [NewVersion],
                        ROW_NUMBER() OVER (
                            PARTITION BY [VarietyId]
                            ORDER BY CASE WHEN [IsCurrent] = 1 THEN 0 ELSE 1 END, [EffectiveDate] DESC, [Version] DESC, [Id] ASC
                        ) AS [CurrentRank]
                    FROM [VarietyLifecycles]
                )
                UPDATE vl
                SET
                    vl.[Version] = r.[NewVersion],
                    vl.[IsCurrent] = CASE WHEN r.[CurrentRank] = 1 AND r.[IsCurrent] = 1 THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END,
                    vl.[ProtocolCode] = CASE
                        WHEN NULLIF(LTRIM(RTRIM(vl.[ProtocolCode])), '') IS NULL
                        THEN CONCAT('VG-', UPPER(LEFT(REPLACE(CONVERT(nvarchar(36), vl.[Id]), '-', ''), 8)), '-V', r.[NewVersion])
                        ELSE vl.[ProtocolCode]
                    END,
                    vl.[ProtocolName] = CASE
                        WHEN NULLIF(LTRIM(RTRIM(vl.[ProtocolName])), N'') IS NULL
                        THEN N'Cooperative VietGAP Protocol'
                        ELSE vl.[ProtocolName]
                    END,
                    vl.[Status] = CASE WHEN r.[CurrentRank] = 1 AND r.[IsCurrent] = 1 THEN 'Published' ELSE 'Superseded' END,
                    vl.[StandardCode] = CASE
                        WHEN NULLIF(LTRIM(RTRIM(vl.[StandardCode])), '') IS NULL
                        THEN 'TCVN 11892-1:2017'
                        ELSE vl.[StandardCode]
                    END,
                    vl.[StandardVersion] = CASE
                        WHEN NULLIF(LTRIM(RTRIM(vl.[StandardVersion])), '') IS NULL
                        THEN '2017'
                        ELSE vl.[StandardVersion]
                    END,
                    vl.[ScopeType] = CASE
                        WHEN NULLIF(LTRIM(RTRIM(vl.[ScopeType])), '') IS NULL
                        THEN 'AllVarietyOrchards'
                        ELSE vl.[ScopeType]
                    END
                FROM [VarietyLifecycles] vl
                INNER JOIN Ranked r ON r.[Id] = vl.[Id];
                """);

            migrationBuilder.Sql("""
                UPDATE ec
                SET
                    ec.[DueWindowStart] = CASE WHEN ec.[DueWindowStart] = '0001-01-01' THEN ec.[ExpectedDate] ELSE ec.[DueWindowStart] END,
                    ec.[DueWindowEnd] = CASE WHEN ec.[DueWindowEnd] = '0001-01-01' THEN DATEADD(day, ISNULL(ca.[AllowedToleranceDays], 3), ec.[ExpectedDate]) ELSE ec.[DueWindowEnd] END,
                    ec.[AssignedOwnerUserId] = COALESCE(ec.[AssignedOwnerUserId], mo.[OwnerId]),
                    ec.[EnforcementLevel] = COALESCE(ca.[EnforcementLevel], 'Mandatory')
                FROM [ExpectedCares] ec
                LEFT JOIN [CareActions] ca ON ca.[Id] = ec.[CareActionId]
                LEFT JOIN [CropSeasonStages] css ON css.[Id] = ec.[CropSeasonStageId]
                LEFT JOIN [CropSeasons] cs ON cs.[Id] = css.[CropSeasonId]
                LEFT JOIN [Zones] z ON z.[Id] = cs.[ZoneId]
                LEFT JOIN [MemberOrchards] mo ON mo.[Id] = z.[MemberOrchardId];
                """);

            migrationBuilder.Sql("""
                INSERT INTO [ProtocolAdoptions] ([Id], [VarietyLifecycleId], [MemberOrchardId], [AdoptionStatus], [AssignedAt], [AcknowledgedAt], [FirstAppliedCropSeasonId])
                SELECT
                    NEWID(),
                    src.[BaselineLifecycleId],
                    src.[MemberOrchardId],
                    'Adopted',
                    SYSUTCDATETIME(),
                    SYSUTCDATETIME(),
                    MIN(src.[CropSeasonId])
                FROM (
                    SELECT DISTINCT cs.[BaselineLifecycleId], z.[MemberOrchardId], cs.[Id] AS [CropSeasonId]
                    FROM [CropSeasons] cs
                    INNER JOIN [Zones] z ON z.[Id] = cs.[ZoneId]
                ) src
                WHERE NOT EXISTS (
                    SELECT 1 FROM [ProtocolAdoptions] pa
                    WHERE pa.[VarietyLifecycleId] = src.[BaselineLifecycleId]
                      AND pa.[MemberOrchardId] = src.[MemberOrchardId]
                )
                GROUP BY src.[BaselineLifecycleId], src.[MemberOrchardId];

                UPDATE scp
                SET
                    scp.[VarietyLifecycleId] = cs.[BaselineLifecycleId],
                    scp.[ProtocolAdoptionId] = pa.[Id]
                FROM [SeasonalCarePlans] scp
                INNER JOIN [CropSeasons] cs ON cs.[Id] = scp.[CropSeasonId]
                INNER JOIN [Zones] z ON z.[Id] = cs.[ZoneId]
                LEFT JOIN [ProtocolAdoptions] pa
                    ON pa.[VarietyLifecycleId] = cs.[BaselineLifecycleId]
                   AND pa.[MemberOrchardId] = z.[MemberOrchardId]
                WHERE scp.[VarietyLifecycleId] = '00000000-0000-0000-0000-000000000000';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_VarietyLifecycles_ApprovedByUserId",
                table: "VarietyLifecycles",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "UQ_Current_VarietyLifecycle_Variety",
                table: "VarietyLifecycles",
                column: "VarietyId",
                unique: true,
                filter: "[IsCurrent] = 1");

            migrationBuilder.CreateIndex(
                name: "UQ_VarietyLifecycle_Variety_Version",
                table: "VarietyLifecycles",
                columns: new[] { "VarietyId", "Version" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_VarietyLifecycles_ScopeType",
                table: "VarietyLifecycles",
                sql: "[ScopeType] IN ('AllVarietyOrchards', 'DesignatedOrchards')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VarietyLifecycles_Status",
                table: "VarietyLifecycles",
                sql: "[Status] IN ('Draft', 'Published', 'Superseded', 'Retired')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SeasonalStages_ExpectedDurationDays",
                table: "SeasonalStages",
                sql: "[ExpectedDurationDays] IS NULL OR [ExpectedDurationDays] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalCarePlans_ProtocolAdoptionId",
                table: "SeasonalCarePlans",
                column: "ProtocolAdoptionId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalCarePlans_VarietyLifecycleId",
                table: "SeasonalCarePlans",
                column: "VarietyLifecycleId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InputProducts_PreHarvestIntervalDays",
                table: "InputProducts",
                sql: "[PreHarvestIntervalDays] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InputProducts_ReEntryIntervalHours",
                table: "InputProducts",
                sql: "[ReEntryIntervalHours] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InputProducts_VietGapPermittedStatus",
                table: "InputProducts",
                sql: "[VietGapPermittedStatus] IN ('Permitted', 'Restricted', 'Prohibited')");

            migrationBuilder.CreateIndex(
                name: "IX_ExpectedCares_AssignedOwnerUserId",
                table: "ExpectedCares",
                column: "AssignedOwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpectedCares_Compliance_DueWindow",
                table: "ExpectedCares",
                columns: new[] { "EnforcementLevel", "ComplianceStatus", "DueWindowEnd" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExpectedCares_ComplianceStatus",
                table: "ExpectedCares",
                sql: "[ComplianceStatus] IN ('Planned', 'TaskScheduled', 'InProgress', 'Verified', 'ExceptionPending', 'ExceptionApproved')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExpectedCares_DueWindow",
                table: "ExpectedCares",
                sql: "[DueWindowEnd] >= [DueWindowStart]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExpectedCares_EnforcementLevel",
                table: "ExpectedCares",
                sql: "[EnforcementLevel] IN ('Mandatory', 'Recommended', 'Advisory')");

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_ReviewedByUserId",
                table: "CarePlanAdjustments",
                column: "ReviewedByUserId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarePlanAdjustments_ApprovalStatus",
                table: "CarePlanAdjustments",
                sql: "[ApprovalStatus] IN ('AutoApproved', 'PendingExceptionReview', 'ApprovedException', 'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarePlanAdjustments_DeviationClassification",
                table: "CarePlanAdjustments",
                sql: "[DeviationClassification] IN ('WithinTolerance', 'MinorDeviation', 'MajorExceptionRequired')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CareActions_AllowedToleranceDays",
                table: "CareActions",
                sql: "[AllowedToleranceDays] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CareActions_EnforcementLevel",
                table: "CareActions",
                sql: "[EnforcementLevel] IN ('Mandatory', 'Recommended', 'Advisory')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CareActions_PreHarvestCutoffDays",
                table: "CareActions",
                sql: "[PreHarvestCutoffDays] IS NULL OR [PreHarvestCutoffDays] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolAdoptions_AcknowledgedByUserId",
                table: "ProtocolAdoptions",
                column: "AcknowledgedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolAdoptions_FirstAppliedCropSeasonId",
                table: "ProtocolAdoptions",
                column: "FirstAppliedCropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolAdoptions_MemberOrchardId",
                table: "ProtocolAdoptions",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "UQ_ProtocolAdoptions_Lifecycle_Orchard",
                table: "ProtocolAdoptions",
                columns: new[] { "VarietyLifecycleId", "MemberOrchardId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CareActions_InputProducts_DefaultInputProductId",
                table: "CareActions",
                column: "DefaultInputProductId",
                principalTable: "InputProducts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_CarePlanAdjustments_Users_ReviewedByUserId",
                table: "CarePlanAdjustments",
                column: "ReviewedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ExpectedCares_Users_AssignedOwnerUserId",
                table: "ExpectedCares",
                column: "AssignedOwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SeasonalCarePlans_ProtocolAdoptions_ProtocolAdoptionId",
                table: "SeasonalCarePlans",
                column: "ProtocolAdoptionId",
                principalTable: "ProtocolAdoptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SeasonalCarePlans_VarietyLifecycles_VarietyLifecycleId",
                table: "SeasonalCarePlans",
                column: "VarietyLifecycleId",
                principalTable: "VarietyLifecycles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VarietyLifecycles_Users_ApprovedByUserId",
                table: "VarietyLifecycles",
                column: "ApprovedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CareActions_InputProducts_DefaultInputProductId",
                table: "CareActions");

            migrationBuilder.DropForeignKey(
                name: "FK_CarePlanAdjustments_Users_ReviewedByUserId",
                table: "CarePlanAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_ExpectedCares_Users_AssignedOwnerUserId",
                table: "ExpectedCares");

            migrationBuilder.DropForeignKey(
                name: "FK_SeasonalCarePlans_ProtocolAdoptions_ProtocolAdoptionId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropForeignKey(
                name: "FK_SeasonalCarePlans_VarietyLifecycles_VarietyLifecycleId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropForeignKey(
                name: "FK_VarietyLifecycles_Users_ApprovedByUserId",
                table: "VarietyLifecycles");

            migrationBuilder.DropTable(
                name: "ProtocolAdoptions");

            migrationBuilder.DropIndex(
                name: "IX_VarietyLifecycles_ApprovedByUserId",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "UQ_Current_VarietyLifecycle_Variety",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "UQ_VarietyLifecycle_Variety_Version",
                table: "VarietyLifecycles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VarietyLifecycles_ScopeType",
                table: "VarietyLifecycles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VarietyLifecycles_Status",
                table: "VarietyLifecycles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SeasonalStages_ExpectedDurationDays",
                table: "SeasonalStages");

            migrationBuilder.DropIndex(
                name: "IX_SeasonalCarePlans_ProtocolAdoptionId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropIndex(
                name: "IX_SeasonalCarePlans_VarietyLifecycleId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InputProducts_PreHarvestIntervalDays",
                table: "InputProducts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InputProducts_ReEntryIntervalHours",
                table: "InputProducts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InputProducts_VietGapPermittedStatus",
                table: "InputProducts");

            migrationBuilder.DropIndex(
                name: "IX_ExpectedCares_AssignedOwnerUserId",
                table: "ExpectedCares");

            migrationBuilder.DropIndex(
                name: "IX_ExpectedCares_Compliance_DueWindow",
                table: "ExpectedCares");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExpectedCares_ComplianceStatus",
                table: "ExpectedCares");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExpectedCares_DueWindow",
                table: "ExpectedCares");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExpectedCares_EnforcementLevel",
                table: "ExpectedCares");

            migrationBuilder.DropIndex(
                name: "IX_CarePlanAdjustments_ReviewedByUserId",
                table: "CarePlanAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarePlanAdjustments_ApprovalStatus",
                table: "CarePlanAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarePlanAdjustments_DeviationClassification",
                table: "CarePlanAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CareActions_AllowedToleranceDays",
                table: "CareActions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CareActions_EnforcementLevel",
                table: "CareActions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CareActions_PreHarvestCutoffDays",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserId",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ApproverCredentialRef",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ApproverFullName",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ApproverTechnicalTitle",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ChangeSummary",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ProtocolCode",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ProtocolName",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ScopeType",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "StandardCode",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "StandardVersion",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "TechnicalReference",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "SeasonalStages");

            migrationBuilder.DropColumn(
                name: "ExpectedDurationDays",
                table: "SeasonalStages");

            migrationBuilder.DropColumn(
                name: "TransitionCriteria",
                table: "SeasonalStages");

            migrationBuilder.DropColumn(
                name: "VietGapClauseRef",
                table: "SeasonalStages");

            migrationBuilder.DropColumn(
                name: "ProtocolAdoptionId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropColumn(
                name: "VarietyLifecycleId",
                table: "SeasonalCarePlans");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "LifecycleStages");

            migrationBuilder.DropColumn(
                name: "VietGapClauseRef",
                table: "LifecycleStages");

            migrationBuilder.DropColumn(
                name: "PreHarvestIntervalDays",
                table: "InputProducts");

            migrationBuilder.DropColumn(
                name: "ReEntryIntervalHours",
                table: "InputProducts");

            migrationBuilder.DropColumn(
                name: "RegistrationCode",
                table: "InputProducts");

            migrationBuilder.DropColumn(
                name: "UsageRestrictionNote",
                table: "InputProducts");

            migrationBuilder.DropColumn(
                name: "VietGapPermittedStatus",
                table: "InputProducts");

            migrationBuilder.DropColumn(
                name: "HasPhiWarning",
                table: "HarvestRecords");

            migrationBuilder.DropColumn(
                name: "PhiWarningDetails",
                table: "HarvestRecords");

            migrationBuilder.DropColumn(
                name: "AssignedOwnerUserId",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "ComplianceStatus",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "DueWindowEnd",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "DueWindowStart",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "EnforcementLevel",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "BaselineRuleSnapshot",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "DeviationClassification",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "ReviewDecisionNote",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "ReviewerCredentialRef",
                table: "CarePlanAdjustments");

            migrationBuilder.DropColumn(
                name: "AllowedToleranceDays",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "EnforcementLevel",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "PreHarvestCutoffDays",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "RecommendedDosage",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "VietGapCriterionCode",
                table: "CareActions");

            migrationBuilder.RenameColumn(
                name: "DefaultInputProductId",
                table: "CareActions",
                newName: "DefaultInventoryItemId");

            migrationBuilder.RenameIndex(
                name: "IX_CareActions_DefaultInputProductId",
                table: "CareActions",
                newName: "IX_CareActions_DefaultInventoryItemId");

            migrationBuilder.AlterColumn<bool>(
                name: "IsCurrent",
                table: "VarietyLifecycles",
                type: "bit",
                nullable: false,
                defaultValue: true,
                oldClrType: typeof(bool),
                oldType: "bit",
                oldDefaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "MemberOrchardId",
                table: "VarietyLifecycles",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_VarietyLifecycles_MemberOrchardId",
                table: "VarietyLifecycles",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_VarietyLifecycles_VarietyId",
                table: "VarietyLifecycles",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "UQ_Current_VarietyLifecycle_Orchard_Variety",
                table: "VarietyLifecycles",
                columns: new[] { "MemberOrchardId", "VarietyId" },
                unique: true,
                filter: "[IsCurrent] = 1");

            migrationBuilder.CreateIndex(
                name: "UQ_VarietyLifecycle_Orchard_Variety_Version",
                table: "VarietyLifecycles",
                columns: new[] { "MemberOrchardId", "VarietyId", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CareActions_InventoryItems_DefaultInventoryItemId",
                table: "CareActions",
                column: "DefaultInventoryItemId",
                principalTable: "InventoryItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_VarietyLifecycles_MemberOrchards_MemberOrchardId",
                table: "VarietyLifecycles",
                column: "MemberOrchardId",
                principalTable: "MemberOrchards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
