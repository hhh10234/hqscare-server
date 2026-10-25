using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLifecycleAndCropSeasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VarietyLifecycles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VarietyLifecycles", x => x.Id);
                    table.CheckConstraint("CK_VarietyLifecycles_Version", "[Version] >= 1");
                    table.ForeignKey(
                        name: "FK_VarietyLifecycles_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VarietyLifecycles_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LifecycleStages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyLifecycleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StageOrder = table.Column<int>(type: "int", nullable: false),
                    StageName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TechnicalGuidance = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LifecycleStages", x => x.Id);
                    table.CheckConstraint("CK_LifecycleStages_StageOrder", "[StageOrder] > 0");
                    table.ForeignKey(
                        name: "FK_LifecycleStages_VarietyLifecycles_VarietyLifecycleId",
                        column: x => x.VarietyLifecycleId,
                        principalTable: "VarietyLifecycles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalStages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LifecycleStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StageOrder = table.Column<int>(type: "int", nullable: false),
                    StageName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalStages", x => x.Id);
                    table.CheckConstraint("CK_SeasonalStages_StageOrder", "[StageOrder] > 0");
                    table.ForeignKey(
                        name: "FK_SeasonalStages_LifecycleStages_LifecycleStageId",
                        column: x => x.LifecycleStageId,
                        principalTable: "LifecycleStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CareActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonalStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Recurrence = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    CycleIntervalDays = table.Column<int>(type: "int", nullable: true),
                    Milestone = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Instructions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DefaultInventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DefaultQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareActions", x => x.Id);
                    table.CheckConstraint("CK_CareActions_DefaultQuantity", "[DefaultQuantity] IS NULL OR [DefaultQuantity] > 0");
                    table.CheckConstraint("CK_CareActions_Recurrence", "[Recurrence] IN ('Recurring', 'OneTime')");
                    table.CheckConstraint("CK_CareActions_RecurrenceRule", "([Recurrence] = 'Recurring' AND [CycleIntervalDays] IS NOT NULL AND [CycleIntervalDays] > 0 AND [Milestone] IS NULL) OR ([Recurrence] = 'OneTime' AND [Milestone] IS NOT NULL AND [CycleIntervalDays] IS NULL)");
                    table.ForeignKey(
                        name: "FK_CareActions_InventoryItems_DefaultInventoryItemId",
                        column: x => x.DefaultInventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CareActions_SeasonalStages_SeasonalStageId",
                        column: x => x.SeasonalStageId,
                        principalTable: "SeasonalStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CropSeasons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CurrentLifecycleStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BaselineLifecycleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InitialSeasonalStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CropSeasons", x => x.Id);
                    table.CheckConstraint("CK_CropSeasons_Dates", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
                    table.CheckConstraint("CK_CropSeasons_Status", "[Status] IN ('Active', 'Closed')");
                    table.ForeignKey(
                        name: "FK_CropSeasons_LifecycleStages_CurrentLifecycleStageId",
                        column: x => x.CurrentLifecycleStageId,
                        principalTable: "LifecycleStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CropSeasons_SeasonalStages_InitialSeasonalStageId",
                        column: x => x.InitialSeasonalStageId,
                        principalTable: "SeasonalStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CropSeasons_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CropSeasons_VarietyLifecycles_BaselineLifecycleId",
                        column: x => x.BaselineLifecycleId,
                        principalTable: "VarietyLifecycles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CropSeasons_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CropSeasonStages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonalStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StageOrder = table.Column<int>(type: "int", nullable: false),
                    StageName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "NotStarted"),
                    ExpectedReviewDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CropSeasonStages", x => x.Id);
                    table.CheckConstraint("CK_CropSeasonStages_Dates", "([StartDate] IS NULL AND [EndDate] IS NULL) OR ([StartDate] IS NOT NULL AND ([EndDate] IS NULL OR [EndDate] >= [StartDate]))");
                    table.CheckConstraint("CK_CropSeasonStages_StageOrder", "[StageOrder] > 0");
                    table.CheckConstraint("CK_CropSeasonStages_Status", "[Status] IN ('NotStarted', 'Active', 'Closed')");
                    table.ForeignKey(
                        name: "FK_CropSeasonStages_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CropSeasonStages_SeasonalStages_SeasonalStageId",
                        column: x => x.SeasonalStageId,
                        principalTable: "SeasonalStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalCarePlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppliedLifecycleVersion = table.Column<int>(type: "int", nullable: false),
                    CreatedDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalCarePlans", x => x.Id);
                    table.CheckConstraint("CK_SeasonalCarePlans_Version", "[AppliedLifecycleVersion] >= 1");
                    table.ForeignKey(
                        name: "FK_SeasonalCarePlans_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExpectedCares",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpectedDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpectedCares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpectedCares_CareActions_CareActionId",
                        column: x => x.CareActionId,
                        principalTable: "CareActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpectedCares_CropSeasonStages_CropSeasonStageId",
                        column: x => x.CropSeasonStageId,
                        principalTable: "CropSeasonStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StageReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FieldObservations = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Decision = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NextReviewDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StageReviews", x => x.Id);
                    table.CheckConstraint("CK_StageReviews_Decision", "[Decision] IN ('Transition', 'Keep')");
                    table.CheckConstraint("CK_StageReviews_KeepRule", "([Decision] = 'Keep' AND [Reason] IS NOT NULL AND LEN(TRIM([Reason])) > 0 AND [NextReviewDate] IS NOT NULL AND [NextReviewDate] > [ReviewDate]) OR ([Decision] = 'Transition')");
                    table.CheckConstraint("CK_StageReviews_Observations", "LEN(TRIM([FieldObservations])) > 0");
                    table.ForeignKey(
                        name: "FK_StageReviews_CropSeasonStages_CropSeasonStageId",
                        column: x => x.CropSeasonStageId,
                        principalTable: "CropSeasonStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CarePlanAdjustments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonalCarePlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalRule = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AdjustedRule = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NewCycleIntervalDays = table.Column<int>(type: "int", nullable: true),
                    LastTaskVerifiedDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarePlanAdjustments", x => x.Id);
                    table.CheckConstraint("CK_CarePlanAdjustments_Reason", "LEN(TRIM([Reason])) > 0");
                    table.ForeignKey(
                        name: "FK_CarePlanAdjustments_CareActions_CareActionId",
                        column: x => x.CareActionId,
                        principalTable: "CareActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarePlanAdjustments_SeasonalCarePlans_SeasonalCarePlanId",
                        column: x => x.SeasonalCarePlanId,
                        principalTable: "SeasonalCarePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CareActions_DefaultInventoryItemId",
                table: "CareActions",
                column: "DefaultInventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_CareActions_SeasonalStageId",
                table: "CareActions",
                column: "SeasonalStageId");

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_CareActionId",
                table: "CarePlanAdjustments",
                column: "CareActionId");

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_EffectiveDate",
                table: "CarePlanAdjustments",
                column: "EffectiveDate");

            migrationBuilder.CreateIndex(
                name: "IX_CarePlanAdjustments_SeasonalCarePlanId",
                table: "CarePlanAdjustments",
                column: "SeasonalCarePlanId");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_BaselineLifecycleId",
                table: "CropSeasons",
                column: "BaselineLifecycleId");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_CurrentLifecycleStageId",
                table: "CropSeasons",
                column: "CurrentLifecycleStageId");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_InitialSeasonalStageId",
                table: "CropSeasons",
                column: "InitialSeasonalStageId");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_StartDate",
                table: "CropSeasons",
                column: "StartDate");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_VarietyId",
                table: "CropSeasons",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasons_ZoneId",
                table: "CropSeasons",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "UQ_ActiveCropSeason_Zone_Variety",
                table: "CropSeasons",
                columns: new[] { "ZoneId", "VarietyId" },
                unique: true,
                filter: "[Status] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasonStages_CropSeasonId_StageOrder",
                table: "CropSeasonStages",
                columns: new[] { "CropSeasonId", "StageOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasonStages_ExpectedReviewDate",
                table: "CropSeasonStages",
                column: "ExpectedReviewDate");

            migrationBuilder.CreateIndex(
                name: "IX_CropSeasonStages_SeasonalStageId",
                table: "CropSeasonStages",
                column: "SeasonalStageId");

            migrationBuilder.CreateIndex(
                name: "UQ_ActiveStage_Per_Season",
                table: "CropSeasonStages",
                column: "CropSeasonId",
                unique: true,
                filter: "[Status] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_ExpectedCares_CareActionId",
                table: "ExpectedCares",
                column: "CareActionId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpectedCares_CropSeasonStageId",
                table: "ExpectedCares",
                column: "CropSeasonStageId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpectedCares_ExpectedDate",
                table: "ExpectedCares",
                column: "ExpectedDate");

            migrationBuilder.CreateIndex(
                name: "IX_LifecycleStages_VarietyLifecycleId",
                table: "LifecycleStages",
                column: "VarietyLifecycleId");

            migrationBuilder.CreateIndex(
                name: "UQ_LifecycleStage_Order",
                table: "LifecycleStages",
                columns: new[] { "VarietyLifecycleId", "StageOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_SeasonalCarePlan_CropSeason",
                table: "SeasonalCarePlans",
                column: "CropSeasonId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalStages_LifecycleStageId",
                table: "SeasonalStages",
                column: "LifecycleStageId");

            migrationBuilder.CreateIndex(
                name: "UQ_SeasonalStage_Order",
                table: "SeasonalStages",
                columns: new[] { "LifecycleStageId", "StageOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StageReviews_CropSeasonStageId",
                table: "StageReviews",
                column: "CropSeasonStageId");

            migrationBuilder.CreateIndex(
                name: "IX_StageReviews_ReviewDate",
                table: "StageReviews",
                column: "ReviewDate");

            migrationBuilder.CreateIndex(
                name: "IX_VarietyLifecycles_EffectiveDate",
                table: "VarietyLifecycles",
                column: "EffectiveDate");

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

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [OperationalExpenses] WHERE [RelatedCropSeasonId] IS NOT NULL AND [RelatedCropSeasonId] NOT IN (SELECT [Id] FROM [CropSeasons]))
    THROW 50000, 'Orphan RelatedCropSeasonId detected in OperationalExpenses table prior to creating foreign key constraint.', 1;
");

            migrationBuilder.AddForeignKey(
                name: "FK_OperationalExpenses_CropSeasons_RelatedCropSeasonId",
                table: "OperationalExpenses",
                column: "RelatedCropSeasonId",
                principalTable: "CropSeasons",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OperationalExpenses_CropSeasons_RelatedCropSeasonId",
                table: "OperationalExpenses");

            migrationBuilder.DropTable(
                name: "CarePlanAdjustments");

            migrationBuilder.DropTable(
                name: "ExpectedCares");

            migrationBuilder.DropTable(
                name: "StageReviews");

            migrationBuilder.DropTable(
                name: "SeasonalCarePlans");

            migrationBuilder.DropTable(
                name: "CareActions");

            migrationBuilder.DropTable(
                name: "CropSeasonStages");

            migrationBuilder.DropTable(
                name: "CropSeasons");

            migrationBuilder.DropTable(
                name: "SeasonalStages");

            migrationBuilder.DropTable(
                name: "LifecycleStages");

            migrationBuilder.DropTable(
                name: "VarietyLifecycles");
        }
    }
}
