using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBuyerShipmentAndMemberSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_RevenueTransactions_Amount",
                table: "RevenueTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments");

            migrationBuilder.AddColumn<decimal>(
                name: "ServiceFeePerUnit",
                table: "SupplyRequestItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PenaltyTerms",
                table: "OutputContracts",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AcceptedServiceFeePerUnit",
                table: "OutputCommitments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "ReconfirmationReminderCount",
                table: "OutputCommitments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpectedHarvestFrom",
                table: "CropSeasons",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpectedHarvestTo",
                table: "CropSeasons",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedYieldKg",
                table: "CropSeasons",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TolerancePercent",
                table: "ContractItems",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "BuyerShipments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShipmentCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ShipmentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuyerShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuyerShipments_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractDeliveryTranches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Deadline = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractDeliveryTranches", x => x.Id);
                    table.CheckConstraint("CK_ContractDeliveryTranches_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_ContractDeliveryTranches_ContractItems_ContractItemId",
                        column: x => x.ContractItemId,
                        principalTable: "ContractItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SettlementStatements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    StatementNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    SaleAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeductionAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PayableAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OutstandingBalance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RespondedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DisputeReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PaymentMethod = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    PaymentReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PaidAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReminderCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementStatements", x => x.Id);
                    table.CheckConstraint("CK_SettlementStatements_Kind", "[Kind] IN ('Original','Adjustment')");
                    table.CheckConstraint("CK_SettlementStatements_Number", "[Status] = 'Draft' OR ([StatementNumber] IS NOT NULL AND [IssuedAt] IS NOT NULL)");
                    table.CheckConstraint("CK_SettlementStatements_Payable", "[PayableAmount] >= 0 AND [OutstandingBalance] >= 0");
                    table.CheckConstraint("CK_SettlementStatements_Payment", "[Status] <> 'Paid' OR ([PaymentDate] IS NOT NULL AND [PaymentMethod] IS NOT NULL AND [PaymentReference] IS NOT NULL)");
                    table.CheckConstraint("CK_SettlementStatements_Status", "[Status] IN ('Draft','Issued','Confirmed','Disputed','Paid','Cancelled')");
                    table.ForeignKey(
                        name: "FK_SettlementStatements_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementStatements_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BuyerReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuyerShipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReasonGroup = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuyerReturns", x => x.Id);
                    table.CheckConstraint("CK_BuyerReturns_ReasonGroup", "[ReasonGroup] IN ('Quality','PesticideResidue','WrongSpecification','Other')");
                    table.ForeignKey(
                        name: "FK_BuyerReturns_BuyerShipments_BuyerShipmentId",
                        column: x => x.BuyerShipmentId,
                        principalTable: "BuyerShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BuyerShipmentLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuyerShipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuyerShipmentLines", x => x.Id);
                    table.CheckConstraint("CK_BuyerShipmentLines_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_BuyerShipmentLines_BuyerShipments_BuyerShipmentId",
                        column: x => x.BuyerShipmentId,
                        principalTable: "BuyerShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BuyerShipmentLines_DeliveryLots_DeliveryLotId",
                        column: x => x.DeliveryLotId,
                        principalTable: "DeliveryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementDeductions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SettlementStatementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    InputHandoverLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsExcluded = table.Column<bool>(type: "bit", nullable: false),
                    ClaimedInputHandoverLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementDeductions", x => x.Id);
                    table.CheckConstraint("CK_SettlementDeductions_Kind", "[Kind] IN ('InputAdvance','ServiceFee','Other')");
                    table.ForeignKey(
                        name: "FK_SettlementDeductions_InputHandoverLines_InputHandoverLineId",
                        column: x => x.InputHandoverLineId,
                        principalTable: "InputHandoverLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementDeductions_SettlementStatements_SettlementStatementId",
                        column: x => x.SettlementStatementId,
                        principalTable: "SettlementStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SettlementLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SettlementStatementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    DeliveryLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementLines", x => x.Id);
                    table.CheckConstraint("CK_SettlementLines_Kind", "[Kind] IN ('Sale','Substandard','Unshipped','SurplusReturned')");
                    table.ForeignKey(
                        name: "FK_SettlementLines_DeliveryLots_DeliveryLotId",
                        column: x => x.DeliveryLotId,
                        principalTable: "DeliveryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementLines_SettlementStatements_SettlementStatementId",
                        column: x => x.SettlementStatementId,
                        principalTable: "SettlementStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BuyerReturnLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuyerReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuyerShipmentLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    SettlementStatementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuyerReturnLines", x => x.Id);
                    table.CheckConstraint("CK_BuyerReturnLines_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_BuyerReturnLines_BuyerReturns_BuyerReturnId",
                        column: x => x.BuyerReturnId,
                        principalTable: "BuyerReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BuyerReturnLines_BuyerShipmentLines_BuyerShipmentLineId",
                        column: x => x.BuyerShipmentLineId,
                        principalTable: "BuyerShipmentLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BuyerReturnLines_SettlementStatements_SettlementStatementId",
                        column: x => x.SettlementStatementId,
                        principalTable: "SettlementStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplyRequestItems_ServiceFee",
                table: "SupplyRequestItems",
                sql: "[ServiceFeePerUnit] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads",
                sql: "[Purpose] IN ('Commercial','FinalDeliveryReceipt','Amendment','BuyerShipment','SettlementPayment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_SettlementTarget",
                table: "StagedUploads",
                sql: "[Purpose] NOT IN ('BuyerShipment','SettlementPayment') OR [TargetContractId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CHK_RevenueTransactions_Amount",
                table: "RevenueTransactions",
                sql: "[Amount] > 0 OR ([Source] = 'CooperativeContract' AND [Amount] <> 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CropSeasons_ExpectedYield",
                table: "CropSeasons",
                sql: "([ExpectedYieldKg] IS NULL AND [ExpectedHarvestFrom] IS NULL AND [ExpectedHarvestTo] IS NULL) OR ([ExpectedYieldKg] > 0 AND [ExpectedHarvestTo] >= [ExpectedHarvestFrom])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ContractItems_Tolerance",
                table: "ContractItems",
                sql: "[TolerancePercent] >= 0 AND [TolerancePercent] <= 20");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments",
                sql: "[DocumentKind] IN ('PurchaseDocument', 'ContractDocument', 'FinalDeliveryReceipt', 'CompletionPhoto', 'FindingPhoto', 'RevenueBill', 'ContractAmendment', 'BuyerShipmentDocument', 'SettlementPaymentReceipt')");

            migrationBuilder.CreateIndex(
                name: "IX_BuyerReturnLines_BuyerReturnId_BuyerShipmentLineId",
                table: "BuyerReturnLines",
                columns: new[] { "BuyerReturnId", "BuyerShipmentLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuyerReturnLines_BuyerShipmentLineId",
                table: "BuyerReturnLines",
                column: "BuyerShipmentLineId");

            migrationBuilder.CreateIndex(
                name: "IX_BuyerReturnLines_SettlementStatementId",
                table: "BuyerReturnLines",
                column: "SettlementStatementId");

            migrationBuilder.CreateIndex(
                name: "IX_BuyerReturns_BuyerShipmentId",
                table: "BuyerReturns",
                column: "BuyerShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_BuyerShipmentLines_BuyerShipmentId_DeliveryLotId",
                table: "BuyerShipmentLines",
                columns: new[] { "BuyerShipmentId", "DeliveryLotId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuyerShipmentLines_DeliveryLotId",
                table: "BuyerShipmentLines",
                column: "DeliveryLotId");

            migrationBuilder.CreateIndex(
                name: "UX_BuyerShipments_Contract_Code",
                table: "BuyerShipments",
                columns: new[] { "OutputContractId", "ShipmentCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractDeliveryTranches_ContractItemId_Sequence",
                table: "ContractDeliveryTranches",
                columns: new[] { "ContractItemId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementDeductions_InputHandoverLineId",
                table: "SettlementDeductions",
                column: "InputHandoverLineId");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementDeductions_SettlementStatementId",
                table: "SettlementDeductions",
                column: "SettlementStatementId");

            migrationBuilder.CreateIndex(
                name: "UX_SettlementDeductions_ClaimedHandoverLine",
                table: "SettlementDeductions",
                column: "ClaimedInputHandoverLineId",
                unique: true,
                filter: "[ClaimedInputHandoverLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementLines_DeliveryLotId",
                table: "SettlementLines",
                column: "DeliveryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementLines_SettlementStatementId",
                table: "SettlementLines",
                column: "SettlementStatementId");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementStatements_MemberOrchardId",
                table: "SettlementStatements",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "UX_SettlementStatements_Draft",
                table: "SettlementStatements",
                columns: new[] { "OutputContractId", "MemberOrchardId" },
                unique: true,
                filter: "[Status] = 'Draft'");

            migrationBuilder.CreateIndex(
                name: "UX_SettlementStatements_Number",
                table: "SettlementStatements",
                column: "StatementNumber",
                unique: true,
                filter: "[StatementNumber] IS NOT NULL");

            // AMENDMENT-v0.9 §8 B5: a declined supplementary request is closed; rows declined before this rule are closed the same way.
            migrationBuilder.Sql("UPDATE SupplementaryRequests SET Status = 2, ClosedAt = COALESCE(RespondedAt, SYSDATETIMEOFFSET()) WHERE ResponseStatus = 3 AND Status = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BuyerReturnLines");

            migrationBuilder.DropTable(
                name: "ContractDeliveryTranches");

            migrationBuilder.DropTable(
                name: "SettlementDeductions");

            migrationBuilder.DropTable(
                name: "SettlementLines");

            migrationBuilder.DropTable(
                name: "BuyerReturns");

            migrationBuilder.DropTable(
                name: "BuyerShipmentLines");

            migrationBuilder.DropTable(
                name: "SettlementStatements");

            migrationBuilder.DropTable(
                name: "BuyerShipments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplyRequestItems_ServiceFee",
                table: "SupplyRequestItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_SettlementTarget",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_RevenueTransactions_Amount",
                table: "RevenueTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CropSeasons_ExpectedYield",
                table: "CropSeasons");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ContractItems_Tolerance",
                table: "ContractItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments");

            migrationBuilder.DropColumn(
                name: "ServiceFeePerUnit",
                table: "SupplyRequestItems");

            migrationBuilder.DropColumn(
                name: "PenaltyTerms",
                table: "OutputContracts");

            migrationBuilder.DropColumn(
                name: "AcceptedServiceFeePerUnit",
                table: "OutputCommitments");

            migrationBuilder.DropColumn(
                name: "ReconfirmationReminderCount",
                table: "OutputCommitments");

            migrationBuilder.DropColumn(
                name: "ExpectedHarvestFrom",
                table: "CropSeasons");

            migrationBuilder.DropColumn(
                name: "ExpectedHarvestTo",
                table: "CropSeasons");

            migrationBuilder.DropColumn(
                name: "ExpectedYieldKg",
                table: "CropSeasons");

            migrationBuilder.DropColumn(
                name: "TolerancePercent",
                table: "ContractItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads",
                sql: "[Purpose] IN ('Commercial','FinalDeliveryReceipt','Amendment')");

            migrationBuilder.AddCheckConstraint(
                name: "CHK_RevenueTransactions_Amount",
                table: "RevenueTransactions",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments",
                sql: "[DocumentKind] IN ('PurchaseDocument', 'ContractDocument', 'FinalDeliveryReceipt', 'CompletionPhoto', 'FindingPhoto', 'RevenueBill', 'ContractAmendment')");
        }
    }
}
