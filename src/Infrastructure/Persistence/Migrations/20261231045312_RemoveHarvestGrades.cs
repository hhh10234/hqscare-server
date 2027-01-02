using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveHarvestGrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RevenueTransactions_HarvestGrades_HarvestGradeId",
                table: "RevenueTransactions");

            migrationBuilder.DropTable(
                name: "HarvestGradeQuantities");

            migrationBuilder.DropTable(
                name: "SeasonProductionSummaryGrades");

            migrationBuilder.DropTable(
                name: "HarvestGrades");

            migrationBuilder.DropIndex(
                name: "IX_RevenueTransactions_HarvestGradeId",
                table: "RevenueTransactions");

            migrationBuilder.DropColumn(
                name: "HarvestGradeId",
                table: "RevenueTransactions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "HarvestGradeId",
                table: "RevenueTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HarvestGrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    GradeName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    GradeOrder = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Active")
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
                name: "HarvestGradeQuantities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    HarvestGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonProductionSummaryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                name: "IX_RevenueTransactions_HarvestGradeId",
                table: "RevenueTransactions",
                column: "HarvestGradeId");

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
                name: "IX_SeasonProductionSummaryGrades_HarvestGradeId",
                table: "SeasonProductionSummaryGrades",
                column: "HarvestGradeId");

            migrationBuilder.CreateIndex(
                name: "UQ_SeasonProductionSummaryGrades_Summary_Grade",
                table: "SeasonProductionSummaryGrades",
                columns: new[] { "SeasonProductionSummaryId", "HarvestGradeId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_RevenueTransactions_HarvestGrades_HarvestGradeId",
                table: "RevenueTransactions",
                column: "HarvestGradeId",
                principalTable: "HarvestGrades",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
