using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVietGapPhiEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasFullOccurrenceHistory",
                table: "ExpectedCares",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "OccurrenceNumber",
                table: "ExpectedCares",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "ExpectedCares",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<Guid>(
                name: "VerifiedCareTaskId",
                table: "ExpectedCares",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExpectedCareOccurrenceNumber",
                table: "CareTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtocolProductBasis",
                table: "CareActions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProtocolProductPhiDays",
                table: "CareActions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtocolProductRegistrationCode",
                table: "CareActions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PhiEvidenceDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    DeliveryLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InputProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TaskResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CurrentVersion = table.Column<int>(type: "int", nullable: false),
                    CurrentStatus = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhiEvidenceDocuments", x => x.Id);
                    table.CheckConstraint("CK_PhiEvidenceDocuments_Scope", "([Kind] = 1 AND [InputProductId] IS NOT NULL AND [DeliveryLotId] IS NULL)\nOR ([Kind] IN (2, 3, 5) AND [InputProductId] IS NULL AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NULL)\nOR ([Kind] = 4 AND [InputProductId] IS NULL AND [DeliveryLotId] IS NOT NULL AND [TaskResourceId] IS NULL)\nOR ([Kind] = 6 AND [InputProductId] IS NOT NULL AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NULL)\nOR ([Kind] = 7 AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NOT NULL)");
                    table.CheckConstraint("CK_PhiEvidenceDocuments_VersionAndStatus", "[CurrentVersion] > 0 AND [CurrentStatus] BETWEEN 1 AND 3 AND [Kind] BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_DeliveryLots_DeliveryLotId",
                        column: x => x.DeliveryLotId,
                        principalTable: "DeliveryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_InputProducts_InputProductId",
                        column: x => x.InputProductId,
                        principalTable: "InputProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_TaskResources_TaskResourceId",
                        column: x => x.TaskResourceId,
                        principalTable: "TaskResources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceDocuments_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VerifiedCareOccurrences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpectedCareId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurrenceNumber = table.Column<int>(type: "int", nullable: false),
                    ExpectedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    VerifiedCareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerifiedCareOccurrences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VerifiedCareOccurrences_CareTasks_VerifiedCareTaskId",
                        column: x => x.VerifiedCareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId",
                        column: x => x.ExpectedCareId,
                        principalTable: "ExpectedCares",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PhiEvidenceRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceReference = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SourceContent = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    LabelEvidenceRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RegistrationCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RegistrationVersion = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ApplicationUse = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ApplicationMethod = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Dose = table.Column<decimal>(type: "decimal(12,4)", precision: 12, scale: 4, nullable: true),
                    MinimumDose = table.Column<decimal>(type: "decimal(12,4)", precision: 12, scale: 4, nullable: true),
                    MaximumDose = table.Column<decimal>(type: "decimal(12,4)", precision: 12, scale: 4, nullable: true),
                    DoseUnit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PreHarvestIntervalDays = table.Column<int>(type: "int", nullable: true),
                    ReEntryIntervalHours = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhiEvidenceRevisions", x => x.Id);
                    table.CheckConstraint("CK_PhiEvidenceRevisions_Intervals", "([PreHarvestIntervalDays] IS NULL OR [PreHarvestIntervalDays] BETWEEN 0 AND 3650)\nAND ([ReEntryIntervalHours] IS NULL OR [ReEntryIntervalHours] BETWEEN 0 AND 3650)");
                    table.CheckConstraint("CK_PhiEvidenceRevisions_Review", "([Status] = 1 AND [ReviewedBy] IS NULL AND [ReviewedAt] IS NULL AND [ReviewReason] IS NULL)\nOR ([Status] IN (2, 3) AND [ReviewedBy] IS NOT NULL AND [ReviewedBy] <> [SubmittedBy]\n    AND [ReviewedAt] >= [SubmittedAt] AND [ReviewedAt] IS NOT NULL AND [ReviewReason] IS NOT NULL)");
                    table.CheckConstraint("CK_PhiEvidenceRevisions_VersionAndDates", "[Version] > 0 AND ([EndDate] IS NULL OR [EndDate] >= [Date])");
                    table.ForeignKey(
                        name: "FK_PhiEvidenceRevisions_PhiEvidenceDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "PhiEvidenceDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceRevisions_PhiEvidenceRevisions_LabelEvidenceRevisionId",
                        column: x => x.LabelEvidenceRevisionId,
                        principalTable: "PhiEvidenceRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceRevisions_Users_ReviewedBy",
                        column: x => x.ReviewedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhiEvidenceRevisions_Users_SubmittedBy",
                        column: x => x.SubmittedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_CropSeasonId_ZoneId_Kind",
                table: "PhiEvidenceDocuments",
                columns: new[] { "CropSeasonId", "ZoneId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_DeliveryLotId",
                table: "PhiEvidenceDocuments",
                column: "DeliveryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_InputProductId",
                table: "PhiEvidenceDocuments",
                column: "InputProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_TaskResourceId",
                table: "PhiEvidenceDocuments",
                column: "TaskResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_VarietyId",
                table: "PhiEvidenceDocuments",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_ZoneId_Kind_InputProductId",
                table: "PhiEvidenceDocuments",
                columns: new[] { "ZoneId", "Kind", "InputProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceDocuments_ZoneId_TaskResourceId_Kind",
                table: "PhiEvidenceDocuments",
                columns: new[] { "ZoneId", "TaskResourceId", "Kind" },
                unique: true,
                filter: "[TaskResourceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceRevisions_DocumentId_Version",
                table: "PhiEvidenceRevisions",
                columns: new[] { "DocumentId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceRevisions_LabelEvidenceRevisionId",
                table: "PhiEvidenceRevisions",
                column: "LabelEvidenceRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceRevisions_ReviewedBy",
                table: "PhiEvidenceRevisions",
                column: "ReviewedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PhiEvidenceRevisions_SubmittedBy",
                table: "PhiEvidenceRevisions",
                column: "SubmittedBy");

            migrationBuilder.CreateIndex(
                name: "IX_VerifiedCareOccurrences_DueDate",
                table: "VerifiedCareOccurrences",
                column: "DueDate");

            migrationBuilder.CreateIndex(
                name: "IX_VerifiedCareOccurrences_ExpectedCareId_OccurrenceNumber",
                table: "VerifiedCareOccurrences",
                columns: new[] { "ExpectedCareId", "OccurrenceNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VerifiedCareOccurrences_VerifiedCareTaskId",
                table: "VerifiedCareOccurrences",
                column: "VerifiedCareTaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhiEvidenceRevisions");

            migrationBuilder.DropTable(
                name: "VerifiedCareOccurrences");

            migrationBuilder.DropTable(
                name: "PhiEvidenceDocuments");

            migrationBuilder.DropColumn(
                name: "HasFullOccurrenceHistory",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "OccurrenceNumber",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "VerifiedCareTaskId",
                table: "ExpectedCares");

            migrationBuilder.DropColumn(
                name: "ExpectedCareOccurrenceNumber",
                table: "CareTasks");

            migrationBuilder.DropColumn(
                name: "ProtocolProductBasis",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "ProtocolProductPhiDays",
                table: "CareActions");

            migrationBuilder.DropColumn(
                name: "ProtocolProductRegistrationCode",
                table: "CareActions");
        }
    }
}
