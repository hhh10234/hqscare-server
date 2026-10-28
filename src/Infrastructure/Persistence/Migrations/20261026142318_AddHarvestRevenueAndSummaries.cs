using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHarvestRevenueAndSummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HarvestGrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GradeName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    GradeOrder = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Active"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HarvestGrades", x => x.Id);
                    table.CheckConstraint("CHK_HarvestGrades_GradeOrder", "[GradeOrder] > 0");
                    table.CheckConstraint("CHK_HarvestGrades_Status", "[Status] IN ('Active', 'Retired')");
                    table.ForeignKey(
                        name: "FK_HarvestGrades_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HarvestGrades_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HarvestRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MeasurementUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EnteredQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalHarvestedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EstimatedDiscardedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    CorrectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HarvestRecords", x => x.Id);
                    table.CheckConstraint("CHK_HarvestRecords_EnteredQuantity", "[EnteredQuantity] > 0 AND [EnteredQuantity] <= 99999999999999.9999");
                    table.CheckConstraint("CHK_HarvestRecords_EstimatedDiscardedQuantity", "[EstimatedDiscardedQuantity] IS NULL OR ([EstimatedDiscardedQuantity] >= 0 AND [EstimatedDiscardedQuantity] <= 99999999999999.9999)");
                    table.CheckConstraint("CHK_HarvestRecords_TotalHarvestedQuantity", "[TotalHarvestedQuantity] > 0 AND [TotalHarvestedQuantity] <= 99999999999999.9999");
                    table.ForeignKey(
                        name: "FK_HarvestRecords_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HarvestRecords_Units_MeasurementUnitId",
                        column: x => x.MeasurementUnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HarvestRecords_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SeasonProductionSummaries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TotalYield = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    PublicationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsPublished = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonProductionSummaries", x => x.Id);
                    table.CheckConstraint("CHK_SeasonProductionSummaries_TotalYield", "[TotalYield] > 0 AND [TotalYield] <= 99999999999999.9999");
                    table.ForeignKey(
                        name: "FK_SeasonProductionSummaries_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeasonProductionSummaries_Users_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RevenueTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    HarvestGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TransactionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevenueTransactions", x => x.Id);
                    table.CheckConstraint("CHK_RevenueTransactions_Amount", "[Amount] > 0");
                    table.CheckConstraint("CHK_RevenueTransactions_Quantity", "[Quantity] IS NULL OR [Quantity] > 0");
                    table.CheckConstraint("CHK_RevenueTransactions_Source", "[Source] IN ('CooperativeContract', 'DirectWholesale', 'Retail', 'Other')");
                    table.CheckConstraint("CHK_RevenueTransactions_UnitPrice", "[UnitPrice] IS NULL OR [UnitPrice] > 0");
                    table.ForeignKey(
                        name: "FK_RevenueTransactions_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RevenueTransactions_HarvestGrades_HarvestGradeId",
                        column: x => x.HarvestGradeId,
                        principalTable: "HarvestGrades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RevenueTransactions_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HarvestGradeQuantities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HarvestGradeQuantities", x => x.Id);
                    table.CheckConstraint("CHK_HarvestGradeQuantities_Quantity", "[Quantity] > 0 AND [Quantity] <= 99999999999999.9999");
                    table.ForeignKey(
                        name: "FK_HarvestGradeQuantities_HarvestGrades_HarvestGradeId",
                        column: x => x.HarvestGradeId,
                        principalTable: "HarvestGrades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HarvestGradeQuantities_HarvestRecords_HarvestRecordId",
                        column: x => x.HarvestRecordId,
                        principalTable: "HarvestRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeasonProductionSummaryGrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonProductionSummaryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GradeName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonProductionSummaryGrades", x => x.Id);
                    table.CheckConstraint("CHK_SeasonProductionSummaryGrades_Quantity", "[Quantity] > 0 AND [Quantity] <= 99999999999999.9999");
                    table.ForeignKey(
                        name: "FK_SeasonProductionSummaryGrades_HarvestGrades_HarvestGradeId",
                        column: x => x.HarvestGradeId,
                        principalTable: "HarvestGrades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeasonProductionSummaryGrades_SeasonProductionSummaries_SeasonProductionSummaryId",
                        column: x => x.SeasonProductionSummaryId,
                        principalTable: "SeasonProductionSummaries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HarvestGradeQuantities_HarvestGradeId",
                table: "HarvestGradeQuantities",
                column: "HarvestGradeId");

            migrationBuilder.CreateIndex(
                name: "UQ_HarvestGradeQuantities_Record_Grade",
                table: "HarvestGradeQuantities",
                columns: new[] { "HarvestRecordId", "HarvestGradeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HarvestGrades_MemberOrchardId_VarietyId_GradeOrder",
                table: "HarvestGrades",
                columns: new[] { "MemberOrchardId", "VarietyId", "GradeOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_HarvestGrades_VarietyId",
                table: "HarvestGrades",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "UQ_HarvestGrades_Orchard_Variety_Name",
                table: "HarvestGrades",
                columns: new[] { "MemberOrchardId", "VarietyId", "GradeName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HarvestRecords_CropSeasonId",
                table: "HarvestRecords",
                column: "CropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_HarvestRecords_MeasurementUnitId",
                table: "HarvestRecords",
                column: "MeasurementUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_HarvestRecords_ZoneId",
                table: "HarvestRecords",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTransactions_CropSeasonId",
                table: "RevenueTransactions",
                column: "CropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTransactions_HarvestGradeId",
                table: "RevenueTransactions",
                column: "HarvestGradeId");

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTransactions_ZoneId",
                table: "RevenueTransactions",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonProductionSummaries_PublishedByUserId",
                table: "SeasonProductionSummaries",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "UQ_SeasonProductionSummaries_CropSeason",
                table: "SeasonProductionSummaries",
                column: "CropSeasonId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonProductionSummaryGrades_HarvestGradeId",
                table: "SeasonProductionSummaryGrades",
                column: "HarvestGradeId");

            migrationBuilder.CreateIndex(
                name: "UQ_SeasonProductionSummaryGrades_Summary_Grade",
                table: "SeasonProductionSummaryGrades",
                columns: new[] { "SeasonProductionSummaryId", "HarvestGradeId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HarvestGradeQuantities");

            migrationBuilder.DropTable(
                name: "RevenueTransactions");

            migrationBuilder.DropTable(
                name: "SeasonProductionSummaryGrades");

            migrationBuilder.DropTable(
                name: "HarvestRecords");

            migrationBuilder.DropTable(
                name: "HarvestGrades");

            migrationBuilder.DropTable(
                name: "SeasonProductionSummaries");
        }
    }
}
