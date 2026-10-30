using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplyChainModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InputCampaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    SupplierArrangement = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RegistrationDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryWindowNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputCampaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutputContracts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractCode = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    BuyerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SigningDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    HandoverDate = table.Column<DateOnly>(type: "date", nullable: true),
                    FinalHandoverDocumentRef = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutputContracts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CampaignItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputCampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EstimatedUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OfferedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    PurchasedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SupplierReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ExpectedDeliveryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignItems_InputCampaigns_InputCampaignId",
                        column: x => x.InputCampaignId,
                        principalTable: "InputCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampaignItems_InputProducts_InputProductId",
                        column: x => x.InputProductId,
                        principalTable: "InputProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CampaignItems_Units_UnitId",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InputHandovers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputCampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HandoverCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    HandoverDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConfirmedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputHandovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InputHandovers_InputCampaigns_InputCampaignId",
                        column: x => x.InputCampaignId,
                        principalTable: "InputCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InputHandovers_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputCampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DeliveryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupplierDeliveries_InputCampaigns_InputCampaignId",
                        column: x => x.InputCampaignId,
                        principalTable: "InputCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FruitTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    QualityCriteria = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Grade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RequiredQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    QuantityDeliveredToBuyer = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    AgreedUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractItems_FruitTypes_FruitTypeId",
                        column: x => x.FruitTypeId,
                        principalTable: "FruitTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractItems_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ContractItems_Units_UnitId",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractItems_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrchardSupplyRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestCode = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublishedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrchardSupplyRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrchardSupplyRequests_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InputDemands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputCampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    AllocatedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    RegistrationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputDemands", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InputDemands_CampaignItems_CampaignItemId",
                        column: x => x.CampaignItemId,
                        principalTable: "CampaignItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InputDemands_InputCampaigns_InputCampaignId",
                        column: x => x.InputCampaignId,
                        principalTable: "InputCampaigns",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InputDemands_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InputHandoverLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputHandoverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HandoverQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    DiscrepancyReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputHandoverLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InputHandoverLines_CampaignItems_CampaignItemId",
                        column: x => x.CampaignItemId,
                        principalTable: "CampaignItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InputHandoverLines_InputHandovers_InputHandoverId",
                        column: x => x.InputHandoverId,
                        principalTable: "InputHandovers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupplierDeliveryLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplierDeliveryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierDeliveryLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupplierDeliveryLines_CampaignItems_CampaignItemId",
                        column: x => x.CampaignItemId,
                        principalTable: "CampaignItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierDeliveryLines_SupplierDeliveries_SupplierDeliveryId",
                        column: x => x.SupplierDeliveryId,
                        principalTable: "SupplierDeliveries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupplementaryRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdditionalQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    RequestDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplementaryRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupplementaryRequests_ContractItems_ContractItemId",
                        column: x => x.ContractItemId,
                        principalTable: "ContractItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SupplementaryRequests_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplyRequestItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrchardSupplyRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityNeeded = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    QualityCriteria = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ResponseDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplyRequestItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupplyRequestItems_ContractItems_ContractItemId",
                        column: x => x.ContractItemId,
                        principalTable: "ContractItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplyRequestItems_OrchardSupplyRequests_OrchardSupplyRequestId",
                        column: x => x.OrchardSupplyRequestId,
                        principalTable: "OrchardSupplyRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContractAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplyRequestItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllocatedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    AllocationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractAllocations_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractAllocations_SupplyRequestItems_SupplyRequestItemId",
                        column: x => x.SupplyRequestItemId,
                        principalTable: "SupplyRequestItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryLots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LotCode = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplyRequestItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HarvestRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupplementaryRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeliveryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveredQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AcceptedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    RejectedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    QualityResult = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Grade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InspectedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    InspectedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryLots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_HarvestRecords_HarvestRecordId",
                        column: x => x.HarvestRecordId,
                        principalTable: "HarvestRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_SupplementaryRequests_SupplementaryRequestId",
                        column: x => x.SupplementaryRequestId,
                        principalTable: "SupplementaryRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_SupplyRequestItems_SupplyRequestItemId",
                        column: x => x.SupplyRequestItemId,
                        principalTable: "SupplyRequestItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryLots_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutputCommitments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplyRequestItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CommittedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CommitmentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CommittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutputCommitments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutputCommitments_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutputCommitments_SupplyRequestItems_SupplyRequestItemId",
                        column: x => x.SupplyRequestItemId,
                        principalTable: "SupplyRequestItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignItems_InputProductId",
                table: "CampaignItems",
                column: "InputProductId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignItems_UnitId",
                table: "CampaignItems",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "UX_CampaignItems_InputCampaignId_InputProductId",
                table: "CampaignItems",
                columns: new[] { "InputCampaignId", "InputProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractAllocations_MemberOrchardId",
                table: "ContractAllocations",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractAllocations_SupplyRequestItemId",
                table: "ContractAllocations",
                column: "SupplyRequestItemId");

            migrationBuilder.CreateIndex(
                name: "UX_ContractAllocations_MemberOrchardId_SupplyRequestItemId",
                table: "ContractAllocations",
                columns: new[] { "MemberOrchardId", "SupplyRequestItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractItems_FruitTypeId",
                table: "ContractItems",
                column: "FruitTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractItems_OutputContractId",
                table: "ContractItems",
                column: "OutputContractId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractItems_UnitId",
                table: "ContractItems",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractItems_VarietyId",
                table: "ContractItems",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_CropSeasonId",
                table: "DeliveryLots",
                column: "CropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_HarvestRecordId",
                table: "DeliveryLots",
                column: "HarvestRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_MemberOrchardId",
                table: "DeliveryLots",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_SupplementaryRequestId",
                table: "DeliveryLots",
                column: "SupplementaryRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_SupplyRequestItemId",
                table: "DeliveryLots",
                column: "SupplyRequestItemId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_ZoneId",
                table: "DeliveryLots",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "UX_DeliveryLots_LotCode",
                table: "DeliveryLots",
                column: "LotCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InputDemands_CampaignItemId",
                table: "InputDemands",
                column: "CampaignItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InputDemands_InputCampaignId",
                table: "InputDemands",
                column: "InputCampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_InputDemands_MemberOrchardId",
                table: "InputDemands",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "UX_InputDemands_MemberOrchardId_CampaignItemId",
                table: "InputDemands",
                columns: new[] { "MemberOrchardId", "CampaignItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InputHandoverLines_CampaignItemId",
                table: "InputHandoverLines",
                column: "CampaignItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InputHandoverLines_InputHandoverId",
                table: "InputHandoverLines",
                column: "InputHandoverId");

            migrationBuilder.CreateIndex(
                name: "UX_InputHandoverLines_InputHandoverId_CampaignItemId",
                table: "InputHandoverLines",
                columns: new[] { "InputHandoverId", "CampaignItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InputHandovers_InputCampaignId",
                table: "InputHandovers",
                column: "InputCampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_InputHandovers_MemberOrchardId",
                table: "InputHandovers",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "UX_InputHandovers_HandoverCode",
                table: "InputHandovers",
                column: "HandoverCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrchardSupplyRequests_OutputContractId",
                table: "OrchardSupplyRequests",
                column: "OutputContractId");

            migrationBuilder.CreateIndex(
                name: "UX_OrchardSupplyRequests_RequestCode",
                table: "OrchardSupplyRequests",
                column: "RequestCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutputCommitments_MemberOrchardId",
                table: "OutputCommitments",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputCommitments_SupplyRequestItemId",
                table: "OutputCommitments",
                column: "SupplyRequestItemId");

            migrationBuilder.CreateIndex(
                name: "UX_OutputCommitments_MemberOrchardId_SupplyRequestItemId",
                table: "OutputCommitments",
                columns: new[] { "MemberOrchardId", "SupplyRequestItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_OutputContracts_ContractCode",
                table: "OutputContracts",
                column: "ContractCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplementaryRequests_ContractItemId",
                table: "SupplementaryRequests",
                column: "ContractItemId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplementaryRequests_MemberOrchardId",
                table: "SupplementaryRequests",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierDeliveries_InputCampaignId",
                table: "SupplierDeliveries",
                column: "InputCampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierDeliveryLines_CampaignItemId",
                table: "SupplierDeliveryLines",
                column: "CampaignItemId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierDeliveryLines_SupplierDeliveryId",
                table: "SupplierDeliveryLines",
                column: "SupplierDeliveryId");

            migrationBuilder.CreateIndex(
                name: "UX_SupplierDeliveryLines_SupplierDeliveryId_CampaignItemId",
                table: "SupplierDeliveryLines",
                columns: new[] { "SupplierDeliveryId", "CampaignItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplyRequestItems_ContractItemId",
                table: "SupplyRequestItems",
                column: "ContractItemId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplyRequestItems_OrchardSupplyRequestId",
                table: "SupplyRequestItems",
                column: "OrchardSupplyRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractAllocations");

            migrationBuilder.DropTable(
                name: "DeliveryLots");

            migrationBuilder.DropTable(
                name: "InputDemands");

            migrationBuilder.DropTable(
                name: "InputHandoverLines");

            migrationBuilder.DropTable(
                name: "OutputCommitments");

            migrationBuilder.DropTable(
                name: "SupplierDeliveryLines");

            migrationBuilder.DropTable(
                name: "SupplementaryRequests");

            migrationBuilder.DropTable(
                name: "InputHandovers");

            migrationBuilder.DropTable(
                name: "SupplyRequestItems");

            migrationBuilder.DropTable(
                name: "CampaignItems");

            migrationBuilder.DropTable(
                name: "SupplierDeliveries");

            migrationBuilder.DropTable(
                name: "ContractItems");

            migrationBuilder.DropTable(
                name: "OrchardSupplyRequests");

            migrationBuilder.DropTable(
                name: "InputCampaigns");

            migrationBuilder.DropTable(
                name: "OutputContracts");
        }
    }
}
