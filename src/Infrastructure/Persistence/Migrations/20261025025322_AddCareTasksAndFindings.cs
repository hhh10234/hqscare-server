using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCareTasksAndFindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InspectionResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InspectionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TargetZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetRowId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetPlantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PlannedCareActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Result = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InspectionResults", x => x.Id);
                    table.CheckConstraint("CHK_InspectionResult_SingleTarget", "([Scope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR ([Scope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR ([Scope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL)");
                    table.CheckConstraint("CK_InspectionResults_Result", "[Result] IN ('NoAbnormality', 'AbnormalityFound')");
                    table.CheckConstraint("CK_InspectionResults_Scope", "[Scope] IN ('Zone', 'Row', 'Plant')");
                    table.ForeignKey(
                        name: "FK_InspectionResults_CareActions_PlannedCareActionId",
                        column: x => x.PlannedCareActionId,
                        principalTable: "CareActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InspectionResults_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InspectionResults_PlantingRows_TargetRowId",
                        column: x => x.TargetRowId,
                        principalTable: "PlantingRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InspectionResults_Plants_TargetPlantId",
                        column: x => x.TargetPlantId,
                        principalTable: "Plants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InspectionResults_Zones_TargetZoneId",
                        column: x => x.TargetZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Workers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PhoneNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Workers_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Findings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InspectionResultId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AffectedScope = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AffectedZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AffectedRowId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AffectedPlantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "OpenMonitoring"),
                    RecordedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ResolvedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Findings", x => x.Id);
                    table.CheckConstraint("CHK_Finding_SingleTarget", "([AffectedScope] = 'Zone' AND [AffectedZoneId] IS NOT NULL AND [AffectedRowId] IS NULL AND [AffectedPlantId] IS NULL) OR ([AffectedScope] = 'Row' AND [AffectedRowId] IS NOT NULL AND [AffectedZoneId] IS NULL AND [AffectedPlantId] IS NULL) OR ([AffectedScope] = 'Plant' AND [AffectedPlantId] IS NOT NULL AND [AffectedZoneId] IS NULL AND [AffectedRowId] IS NULL)");
                    table.CheckConstraint("CK_Findings_AffectedScope", "[AffectedScope] IN ('Zone', 'Row', 'Plant')");
                    table.CheckConstraint("CK_Findings_Status", "[Status] IN ('OpenMonitoring', 'UnderTreatment', 'Resolved')");
                    table.ForeignKey(
                        name: "FK_Findings_InspectionResults_InspectionResultId",
                        column: x => x.InspectionResultId,
                        principalTable: "InspectionResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Findings_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Findings_PlantingRows_AffectedRowId",
                        column: x => x.AffectedRowId,
                        principalTable: "PlantingRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Findings_Plants_AffectedPlantId",
                        column: x => x.AffectedPlantId,
                        principalTable: "Plants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Findings_Zones_AffectedZoneId",
                        column: x => x.AffectedZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CareTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TaskType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TargetScope = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TargetZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetRowId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetPlantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExpectedCareId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CropSeasonStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FindingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExecutionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    WorkInstructions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ExecutionMethod = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Personal"),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Scheduled"),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReworkReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ChosenTreatment = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InvitationTokenHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    InvitationProtectedToken = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsInvitationActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    CompletionPayload = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TotalLaborCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CycleIntervalDays = table.Column<int>(type: "int", nullable: true),
                    NextExpectedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareTasks", x => x.Id);
                    table.CheckConstraint("CK_CareTasks_CycleIntervalDays_Positive", "[CycleIntervalDays] IS NULL OR [CycleIntervalDays] > 0");
                    table.CheckConstraint("CK_CareTasks_ExecutionMethod", "[ExecutionMethod] IN ('Personal', 'Worker')");
                    table.CheckConstraint("CK_CareTasks_Status", "[Status] IN ('Scheduled', 'InProgress', 'Completed', 'Verified', 'Cancelled')");
                    table.CheckConstraint("CK_CareTasks_TargetScope", "[TargetScope] IN ('Zone', 'Row', 'Plant', 'SpecificPlants')");
                    table.CheckConstraint("CK_CareTasks_TaskType", "[TaskType] IN ('RoutineCare', 'Corrective')");
                    table.CheckConstraint("CK_CareTasks_TotalLaborCost_NonNegative", "[TotalLaborCost] IS NULL OR [TotalLaborCost] >= 0");
                    table.ForeignKey(
                        name: "FK_CareTasks_CropSeasonStages_CropSeasonStageId",
                        column: x => x.CropSeasonStageId,
                        principalTable: "CropSeasonStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CareTasks_ExpectedCares_ExpectedCareId",
                        column: x => x.ExpectedCareId,
                        principalTable: "ExpectedCares",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_Findings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "Findings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CareTasks_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_PlantingRows_TargetRowId",
                        column: x => x.TargetRowId,
                        principalTable: "PlantingRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_Plants_TargetPlantId",
                        column: x => x.TargetPlantId,
                        principalTable: "Plants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_Users_VerifiedByUserId",
                        column: x => x.VerifiedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareTasks_Zones_TargetZoneId",
                        column: x => x.TargetZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FindingObservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FindingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObservationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Observation = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FindingObservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FindingObservations_Findings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "Findings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CareTaskPlants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareTaskPlants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CareTaskPlants_CareTasks_CareTaskId",
                        column: x => x.CareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CareTaskPlants_Plants_PlantId",
                        column: x => x.PlantId,
                        principalTable: "Plants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CareTaskWorkers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareTaskWorkers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CareTaskWorkers_CareTasks_CareTaskId",
                        column: x => x.CareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CareTaskWorkers_Workers_WorkerId",
                        column: x => x.WorkerId,
                        principalTable: "Workers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProgressUpdates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdateTime = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    IssueFlag = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "None")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProgressUpdates", x => x.Id);
                    table.CheckConstraint("CK_ProgressUpdates_IssueFlag", "[IssueFlag] IN ('None', 'MaterialShortage', 'ToolIssue')");
                    table.ForeignKey(
                        name: "FK_ProgressUpdates_CareTasks_CareTaskId",
                        column: x => x.CareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProgressUpdates_Workers_WorkerId",
                        column: x => x.WorkerId,
                        principalTable: "Workers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskResources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ActualQuantityUsed = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    ReturnedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    DamagedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    LostQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    CostBasisAtPosting = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskResources", x => x.Id);
                    table.CheckConstraint("CK_TaskResources_ActualQuantityUsed_NonNegative", "[ActualQuantityUsed] IS NULL OR [ActualQuantityUsed] >= 0");
                    table.CheckConstraint("CK_TaskResources_CostBasisAtPosting_NonNegative", "[CostBasisAtPosting] IS NULL OR [CostBasisAtPosting] >= 0");
                    table.CheckConstraint("CK_TaskResources_DamagedQuantity_NonNegative", "[DamagedQuantity] IS NULL OR [DamagedQuantity] >= 0");
                    table.CheckConstraint("CK_TaskResources_LostQuantity_NonNegative", "[LostQuantity] IS NULL OR [LostQuantity] >= 0");
                    table.CheckConstraint("CK_TaskResources_PlannedQuantity_Positive", "[PlannedQuantity] > 0");
                    table.CheckConstraint("CK_TaskResources_ReturnedQuantity_NonNegative", "[ReturnedQuantity] IS NULL OR [ReturnedQuantity] >= 0");
                    table.ForeignKey(
                        name: "FK_TaskResources_CareTasks_CareTaskId",
                        column: x => x.CareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TaskResources_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CareTaskPlants_PlantId",
                table: "CareTaskPlants",
                column: "PlantId");

            migrationBuilder.CreateIndex(
                name: "UQ_CareTaskPlant",
                table: "CareTaskPlants",
                columns: new[] { "CareTaskId", "PlantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_CropSeasonId",
                table: "CareTasks",
                column: "CropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_CropSeasonStageId",
                table: "CareTasks",
                column: "CropSeasonStageId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_ExecutionDate",
                table: "CareTasks",
                column: "ExecutionDate");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_ExpectedCareId",
                table: "CareTasks",
                column: "ExpectedCareId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_FindingId",
                table: "CareTasks",
                column: "FindingId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_InvitationTokenHash",
                table: "CareTasks",
                column: "InvitationTokenHash",
                unique: true,
                filter: "[InvitationTokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_MemberOrchardId",
                table: "CareTasks",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_TargetPlantId",
                table: "CareTasks",
                column: "TargetPlantId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_TargetRowId",
                table: "CareTasks",
                column: "TargetRowId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_TargetZoneId",
                table: "CareTasks",
                column: "TargetZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTasks_VerifiedByUserId",
                table: "CareTasks",
                column: "VerifiedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CareTaskWorkers_WorkerId",
                table: "CareTaskWorkers",
                column: "WorkerId");

            migrationBuilder.CreateIndex(
                name: "UQ_CareTaskWorker",
                table: "CareTaskWorkers",
                columns: new[] { "CareTaskId", "WorkerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FindingObservations_FindingId",
                table: "FindingObservations",
                column: "FindingId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_AffectedPlantId",
                table: "Findings",
                column: "AffectedPlantId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_AffectedRowId",
                table: "Findings",
                column: "AffectedRowId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_AffectedZoneId",
                table: "Findings",
                column: "AffectedZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_InspectionResultId",
                table: "Findings",
                column: "InspectionResultId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_MemberOrchardId",
                table: "Findings",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_RecordedDate",
                table: "Findings",
                column: "RecordedDate");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_Unresolved",
                table: "Findings",
                columns: new[] { "MemberOrchardId", "Status" },
                filter: "[Status] <> 'Resolved'");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_InspectionDate",
                table: "InspectionResults",
                column: "InspectionDate");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_MemberOrchardId",
                table: "InspectionResults",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_PlannedCareActionId",
                table: "InspectionResults",
                column: "PlannedCareActionId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_TargetPlantId",
                table: "InspectionResults",
                column: "TargetPlantId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_TargetRowId",
                table: "InspectionResults",
                column: "TargetRowId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionResults_TargetZoneId",
                table: "InspectionResults",
                column: "TargetZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_ProgressUpdates_CareTaskId",
                table: "ProgressUpdates",
                column: "CareTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_ProgressUpdates_WorkerId",
                table: "ProgressUpdates",
                column: "WorkerId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskResources_InventoryItemId",
                table: "TaskResources",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "UQ_TaskResource_Task_Item",
                table: "TaskResources",
                columns: new[] { "CareTaskId", "InventoryItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workers_MemberOrchardId",
                table: "Workers",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "UQ_Worker_Orchard_Phone",
                table: "Workers",
                columns: new[] { "MemberOrchardId", "PhoneNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_OperationalExpenses_CareTasks_RelatedCareTaskId",
                table: "OperationalExpenses",
                column: "RelatedCareTaskId",
                principalTable: "CareTasks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OperationalExpenses_CareTasks_RelatedCareTaskId",
                table: "OperationalExpenses");

            migrationBuilder.DropTable(
                name: "CareTaskPlants");

            migrationBuilder.DropTable(
                name: "CareTaskWorkers");

            migrationBuilder.DropTable(
                name: "FindingObservations");

            migrationBuilder.DropTable(
                name: "ProgressUpdates");

            migrationBuilder.DropTable(
                name: "TaskResources");

            migrationBuilder.DropTable(
                name: "Workers");

            migrationBuilder.DropTable(
                name: "CareTasks");

            migrationBuilder.DropTable(
                name: "Findings");

            migrationBuilder.DropTable(
                name: "InspectionResults");
        }
    }
}
