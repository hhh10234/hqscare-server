using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Endpoints;

[TestFixture]
public class OpenApiContractIntegrationTests
{
    private static readonly Regex _operationIdRegex = new("^[A-Za-z0-9]+_[A-Za-z0-9]+$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> _expectedOperationIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["post /api/contract-document-uploads"] = "ContractDocumentUploads_Upload",
        ["get /api/contract-document-uploads/{id}"] = "ContractDocumentUploads_GetReceipt",
        ["post /api/output-contracts/{id}/supply-requests"] = "SupplyRequests_Create",
        ["put /api/supply-requests/{id}"] = "SupplyRequests_Update",
        ["post /api/supply-requests/{id}/publish"] = "SupplyRequests_Publish",
        ["post /api/supply-requests/{id}/changes"] = "SupplyRequests_Change",
        ["post /api/supply-requests/{id}/close"] = "SupplyRequests_Close",
        ["post /api/output-contracts/{id}/items/{itemId}/supplementary-requests"] = "SupplementaryRequests_Create",
        ["get /api/supplementary-requests"] = "SupplementaryRequests_GetPaged",
        ["get /api/supplementary-requests/{id}"] = "SupplementaryRequests_GetById",
        ["post /api/orchards/{orchardId}/delivery-lots"] = "DeliveryLots_Create",
        ["get /api/delivery-lots/{id}"] = "DeliveryLots_GetById",
        ["get /api/delivery-lots"] = "DeliveryLots_GetPaged",
        ["post /api/delivery-lots/{id}/inspect"] = "DeliveryLots_Inspect",
        ["put /api/delivery-lots/{id}"] = "DeliveryLots_Update",
        ["post /api/delivery-lots/{id}/cancel"] = "DeliveryLots_Cancel",
        ["post /api/delivery-lots/{id}/inspection-corrections"] = "DeliveryLots_CorrectInspection",
        ["post /api/delivery-lots/{id}/receipt"] = "DeliveryLots_Receive",
        ["post /api/delivery-lots/{id}/receipt-corrections"] = "DeliveryLots_CorrectReceipt",
        ["post /api/delivery-lots/{id}/receipt-response"] = "DeliveryLots_RespondToReceipt",
        ["get /api/grade-suggestions"] = "GradeSuggestions_Get",
        ["post /api/supply-requests/{id}/close-registration"] = "OfferResponses_CloseRegistration",
        ["get /api/orchards/{orchardId}/allocations"] = "OfferResponses_GetOrchardAllocations",
        ["post /api/orchards/{orchardId}/allocations/{id}/response"] = "OfferResponses_RespondToAllocation",
        ["post /api/orchards/{orchardId}/supplementary-requests/{id}/response"] = "OfferResponses_RespondToSupplementary",
        ["post /api/orchards/{orchardId}/output-commitments/{id}/adjustment-requests"] = "OfferResponses_RequestAdjustment",
        ["get /api/output-contracts/{id}/adjustment-requests"] = "OfferResponses_GetAdjustments",
        ["post /api/commitment-adjustments/{id}/decision"] = "OfferResponses_DecideAdjustment",
        ["get /api/care-tasks/{id}/progress-updates"] = "CareTasks_GetProgressUpdates",
        ["patch /api/crop-seasons/{id}"] = "CropSeasons_Rename",
        ["put /api/crop-seasons/{id}"] = "CropSeasons_Update",
        ["put /api/crop-seasons/{id}/expected-yield"] = "CropSeasons_SetExpectedYield",
        ["post /api/crop-seasons/{id}/close"] = "CropSeasons_Close",
        ["post /api/crop-seasons/{id}/cancel"] = "CropSeasons_Cancel",
        ["put /api/orchards/{orchardId}/findings/{findingId}"] = "Findings_Correct",
        ["post /api/orchards/{orchardId}/findings/{findingId}/cancel"] = "Findings_Cancel",
        ["put /api/input-campaigns/{campaignId}/draft"] = "InputCampaigns_UpdateDraft",
        ["delete /api/input-campaigns/{campaignId}/draft"] = "InputCampaigns_DeleteDraft",
        ["post /api/input-campaigns/{campaignId}/close-registration"] = "InputCampaigns_CloseRegistration",
        ["post /api/input-campaigns/{campaignId}/cancel"] = "InputCampaigns_Cancel",
        ["put /api/orchards/{orchardId}/inspections/{inspectionId}"] = "Inspections_Correct",
        ["post /api/orchards/{orchardId}/inventory-items/{itemId}/receipts/{receiptId}/price-correction"] = "InventoryItems_CorrectReceiptPrice",
        ["delete /api/notifications/{id}"] = "Notifications_DeleteNotification",
        ["put /api/orchards/{orchardId}/operational-expenses/{expenseId}"] = "OperationalExpenses_Correct",
        ["post /api/orchards/{orchardId}/operational-expenses/{expenseId}/void"] = "OperationalExpenses_Void",
        ["get /api/output-contracts/{id}/shipment-proposal"] = "BuyerShipments_GetProposal",
        ["get /api/output-contracts/{id}/shipments"] = "BuyerShipments_GetList",
        ["post /api/output-contracts/{id}/shipments"] = "BuyerShipments_Record",
        ["post /api/output-contracts/{id}/shipments/{shipmentId}/returns"] = "BuyerShipments_RecordReturn",
        ["put /api/output-contracts/{id}/items/{itemId}/delivery-schedule"] = "OutputContracts_SetDeliverySchedule",
        ["get /api/output-contracts/{id}/settlement-statements"] = "SettlementStatements_GetList",
        ["post /api/output-contracts/{id}/settlement-statements/prepare"] = "SettlementStatements_Prepare",
        ["put /api/output-contracts/{id}/settlement-statements/{statementId}"] = "SettlementStatements_UpdateDeductions",
        ["post /api/output-contracts/{id}/settlement-statements/issue"] = "SettlementStatements_Issue",
        ["post /api/output-contracts/{id}/settlement-statements/{statementId}/cancel"] = "SettlementStatements_Cancel",
        ["post /api/output-contracts/{id}/settlement-statements/{statementId}/payment"] = "SettlementStatements_RecordPayment",
        ["get /api/orchards/{orchardId}/settlement-statements"] = "SettlementStatements_GetOrchardList",
        ["post /api/orchards/{orchardId}/settlement-statements/{id}/response"] = "SettlementStatements_Respond",
        ["get /api/supply-capacity"] = "SupplyCapacity_Get",
        ["put /api/output-contracts/{contractId}/supplementary-requests/{id}"] = "SupplementaryRequests_Correct",
        ["post /api/output-contracts/{contractId}/supplementary-requests/{id}/close"] = "SupplementaryRequests_Close",
        ["delete /api/variety-lifecycles/{id}/draft"] = "VarietyLifecycles_DeleteDraft",
        ["put /api/output-contracts/{id}"] = "OutputContracts_Update",
        ["get /api/output-contracts/{id}/amendments"] = "OutputContracts_GetAmendments",
        ["get /api/output-contracts/{id}/allocations"] = "OfferResponses_GetContractAllocations",
        ["put /api/output-contracts/{id}/allocations"] = "Allocations_Apply",
        ["post /api/output-contracts/{id}/allocations/preview"] = "Allocations_Preview",
        ["get /api/output-contracts/{id}/commitments"] = "ContractCommitments_GetPaged",
        ["get /api/output-contracts/{id}/commitments/summary"] = "ContractCommitments_GetSummary",
        ["put /api/orchards/{orchardId}/output-commitments/{id}"] = "Commitments_Revise",
        ["post /api/orchards/{orchardId}/output-commitments/{id}/withdraw"] = "Commitments_Withdraw",
        ["post /api/orchards/{orchardId}/output-commitments/{id}/reconfirm"] = "Commitments_Reconfirm",
        ["post /api/orchards/{orchardId}/output-commitments"] = "Commitments_Submit",
        ["get /api/orchards/{orchardId}/output-commitments"] = "Commitments_GetPaged",
        ["get /api/orchards/{orchardId}/output-commitments/{id}"] = "Commitments_GetById",
        ["get /api/supply-requests"] = "SupplyRequests_GetPaged",
        ["get /api/supply-requests/{id}"] = "SupplyRequests_GetById",
        ["post /api/output-contracts"] = "OutputContracts_Create",
        ["get /api/output-contracts/{id}"] = "OutputContracts_GetById",
        ["post /api/output-contracts/{id}/complete"] = "OutputContracts_Complete",
        ["post /api/output-contracts/{id}/close-short"] = "OutputContracts_CloseShort",
        ["post /api/output-contracts/{id}/cancel"] = "OutputContracts_Cancel",
        ["get /api/output-contracts/{id}/attachments"] = "OutputContracts_GetAttachments",
        ["post /api/output-contracts/{id}/attachments/{attachmentId}/removal"] = "OutputContracts_RemoveAttachment",
        ["get /api/output-contracts/{id}/attachments/{attachmentId}/content"] = "OutputContracts_GetAttachmentContent",
        ["get /api/orchards/{orchardId}/supply-contributions"] = "OrchardSupplyContributions_GetPaged",
        ["get /api/output-contracts/{id}/fulfillment"] = "Fulfillment_GetContributions",
        ["get /api/output-contracts/{id}/fulfillment/summary"] = "Fulfillment_GetSummary",
        ["get /api/input-campaigns/{campaignId}/demand-summary/export"] = "InputCampaigns_ExportDemandSummary",
        ["get /api/input-documents/{targetType}/{targetId}"] = "CoordinationDocuments_GetPaged",
        ["post /api/input-documents/{targetType}/{targetId}"] = "CoordinationDocuments_Upload",
        ["get /api/input-documents/{targetType}/{targetId}/{id}"] = "CoordinationDocuments_Download",
        ["get /api/account/me"] = "Account_GetMyProfile",
        ["put /api/account/me"] = "Account_UpdateProfile",
        ["post /api/account/change-password"] = "Account_ChangePassword",
        ["post /api/account/recovery-email/request"] = "Account_RequestRecoveryEmailChange",
        ["post /api/account/recovery-email/confirm"] = "Account_ConfirmRecoveryEmailChange",
        ["post /api/account/email-verification/request"] = "Account_RequestEmailVerification",
        ["post /api/account/email-verification/confirm"] = "Account_ConfirmEmailVerification",
        ["post /api/orchard-owners/{id}/reset-access"] = "Users_ResetOrchardOwnerAccess",
        ["post /api/auth/access-reset/confirm"] = "Auth_ConfirmAccessReset",
        ["post /api/orchard-owners"] = "Users_CreateOrchardOwner",
        ["post /api/auth/login"] = "Auth_Login",
        ["post /api/auth/refresh-token"] = "Auth_RefreshToken",
        ["post /api/auth/logout"] = "Auth_Logout",
        ["post /api/auth/password-reset/request"] = "Auth_RequestPasswordReset",
        ["post /api/auth/password-reset/confirm"] = "Auth_ConfirmPasswordReset",
        ["get /api/orchard-owners"] = "Users_GetOrchardOwnersPaged",
        ["get /api/orchard-owners/{id}"] = "Users_GetOrchardOwnerById",
        ["put /api/orchard-owners/{id}"] = "Users_UpdateOrchardOwner",
        ["post /api/orchard-owners/{id}/email-change"] = "Users_RequestOrchardOwnerEmailChange",
        ["put /api/orchard-owners/{id}/status"] = "Users_ToggleOrchardOwnerStatus",
        ["post /api/orchard-owners/{id}/unlock"] = "Users_UnlockOrchardOwner",
        ["get /api/member-orchards/available"] = "MemberOrchards_GetAvailable",
        ["post /api/plants/{id}/status-changes"] = "Plants_ChangeStatus",
        ["post /api/plants/positions/{positionId}/replacements"] = "Plants_Replace",
        ["get /api/plants/{id}"] = "Plants_GetById",
        ["put /api/plants/{id}"] = "Plants_UpdateInformation",
        ["get /api/plants/positions/{positionId}/history"] = "Plants_GetPositionHistory",
        ["post /api/orchards/{orchardId}/plants/registrations"] = "Plants_RegisterPlants",
        ["get /api/orchardmap"] = "OrchardMap_GetMap",
        ["get /api/orchardmap/search"] = "OrchardMap_Search",
        ["get /api/orchards/{orchardId}/boundary"] = "Orchards_GetBoundary",
        ["post /api/orchards/{orchardId}/boundary"] = "Orchards_ConfigureBoundary",
        ["get /api/orchards/{orchardId}/zones"] = "Orchards_GetZones",
        ["get /api/orchards/{orchardId}/zones/all"] = "Orchards_GetAllZones",
        ["post /api/orchards/{orchardId}/zones"] = "Orchards_CreateZone",
        ["get /api/orchards/{orchardId}/zones/{zoneId}"] = "Orchards_GetZone",
        ["put /api/orchards/{orchardId}/zones/{zoneId}"] = "Orchards_UpdateZone",
        ["delete /api/orchards/{orchardId}/zones/{zoneId}"] = "Orchards_DeleteZone",
        ["get /api/orchards/{orchardId}/spatial-summary"] = "Orchards_GetSpatialSummary",
        ["get /api/orchards/{orchardId}/care-schedule"] = "Orchards_GetCareSchedule",
        ["get /api/orchards/{orchardId}/zones/{zoneId}/rows"] = "PlantingRows_GetRows",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows"] = "PlantingRows_CreateRow",
        ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = "PlantingRows_GetRow",
        ["put /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = "PlantingRows_UpdateRow",
        ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = "PlantingRows_DeleteRow",
        ["get /api/crop-catalog/fruit-types"] = "CropCatalog_GetFruitTypes",
        ["get /api/crop-catalog/varieties"] = "CropCatalog_GetVarieties",
        ["get /api/fruit-types"] = "FruitTypes_GetPaged",
        ["get /api/fruit-types/{id}"] = "FruitTypes_GetById",
        ["post /api/fruit-types"] = "FruitTypes_Create",
        ["put /api/fruit-types/{id}"] = "FruitTypes_Update",
        ["put /api/fruit-types/{id}/status"] = "FruitTypes_UpdateStatus",
        ["get /api/input-products"] = "InputProducts_GetPaged",
        ["get /api/input-products/categories"] = "InputProducts_GetCategories",
        ["get /api/input-products/{id}"] = "InputProducts_GetById",
        ["post /api/input-products"] = "InputProducts_Create",
        ["put /api/input-products/{id}"] = "InputProducts_Update",
        ["put /api/input-products/{id}/status"] = "InputProducts_UpdateStatus",
        ["delete /api/input-products/{id}"] = "InputProducts_Delete",
        ["get /api/orchards/{orchardId}/inventory-items"] = "InventoryItems_GetItems",
        ["get /api/orchards/{orchardId}/inventory-items/{itemId}"] = "InventoryItems_GetItem",
        ["get /api/orchards/{orchardId}/inventory-items/{itemId}/movements"] = "InventoryItems_GetMovements",
        ["post /api/orchards/{orchardId}/inventory-items"] = "InventoryItems_CreateItem",
        ["put /api/orchards/{orchardId}/inventory-items/{itemId}"] = "InventoryItems_UpdateItem",
        ["put /api/orchards/{orchardId}/inventory-items/{itemId}/status"] = "InventoryItems_UpdateItemStatus",
        ["post /api/orchards/{orchardId}/inventory-items/{itemId}/receipts"] = "InventoryItems_RecordMaterialReceipt",
        ["post /api/orchards/{orchardId}/inventory-items/{itemId}/tool-purchases"] = "InventoryItems_RecordToolPurchase",
        ["post /api/orchards/{orchardId}/inventory-items/{itemId}/adjustments"] = "InventoryItems_RecordStockAdjustment",
        ["post /api/orchards/{orchardId}/inventory-items/{itemId}/tool-status-changes"] = "InventoryItems_RecordToolStatusChange",
        ["get /api/orchards/{orchardId}/care-tasks/executed"] = "CareTasks_GetExecutedTasks",
        ["get /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost"] = "CareTasks_GetLaborCost",
        ["put /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost"] = "CareTasks_RecordLaborCost",
        ["get /api/orchards/{orchardId}/operational-expenses"] = "OperationalExpenses_GetList",
        ["get /api/orchards/{orchardId}/operational-expenses/{expenseId}"] = "OperationalExpenses_GetById",
        ["post /api/orchards/{orchardId}/operational-expenses"] = "OperationalExpenses_Create",
        ["get /api/orchards/{orchardId}/operational-cost-summary"] = "OperationalCostSummary_Get",
        ["get /api/orchards/{orchardId}/material-consumption"] = "MaterialConsumption_Get",
        ["get /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades"] = "HarvestGrades_GetList",
        ["get /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = "HarvestGrades_GetById",
        ["post /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades"] = "HarvestGrades_Create",
        ["put /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = "HarvestGrades_Update",
        ["post /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}/retire"] = "HarvestGrades_Retire",
        ["delete /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = "HarvestGrades_Delete",
        ["get /api/crop-seasons/{cropSeasonId}/harvests"] = "HarvestRecords_GetList",
        ["get /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}"] = "HarvestRecords_GetById",
        ["post /api/crop-seasons/{cropSeasonId}/harvests"] = "HarvestRecords_Create",
        ["put /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}"] = "HarvestRecords_Correct",
        ["get /api/crop-seasons/{cropSeasonId}/results"] = "CropSeasonResults_Get",
        ["get /api/input-campaigns"] = "InputCampaigns_GetPaged",
        ["get /api/input-campaigns/{id}"] = "InputCampaigns_GetById",
        ["get /api/input-campaigns/{campaignId}/items"] = "InputCampaigns_GetItemsPaged",
        ["get /api/input-campaigns/{campaignId}/my-demands"] = "InputDemands_GetMinePaged",
        ["get /api/input-campaigns/{campaignId}/demands"] = "InputDemands_GetPaged",
        ["get /api/input-campaigns/{campaignId}/demand-summary"] = "InputCampaigns_GetDemandSummaryPaged",
        ["get /api/input-campaigns/{campaignId}/allocations"] = "InputDemands_GetAllocationsPaged",
        ["get /api/input-campaigns/{campaignId}/supplier-deliveries"] = "SupplierDeliveries_GetPaged",
        ["get /api/input-campaigns/{campaignId}/supplier-deliveries/{id}"] = "SupplierDeliveries_GetById",
        ["get /api/input-campaigns/{campaignId}/supplier-deliveries/{id}/lines"] = "SupplierDeliveries_GetLinesPaged",
        ["get /api/input-handovers"] = "InputHandovers_GetPaged",
        ["get /api/input-handovers/{id}"] = "InputHandovers_GetById",
        ["get /api/input-handovers/{id}/lines"] = "InputHandovers_GetLinesPaged",
        ["post /api/input-campaigns"] = "InputCampaigns_Create",
        ["post /api/input-campaigns/{campaignId}/publish"] = "InputCampaigns_Publish",
        ["post /api/input-campaigns/{campaignId}/demands"] = "InputDemands_Register",
        ["put /api/input-campaigns/{campaignId}/demands/{id}"] = "InputDemands_Update",
        ["post /api/input-campaigns/{campaignId}/demands/{id}/withdraw"] = "InputDemands_Withdraw",
        ["post /api/input-campaigns/{campaignId}/confirm-purchase"] = "InputCampaigns_ConfirmPurchase",
        ["put /api/input-campaigns/{campaignId}/allocations"] = "InputDemands_SetAllocations",
        ["post /api/input-campaigns/{campaignId}/supplier-deliveries"] = "SupplierDeliveries_Create",
        ["post /api/input-campaigns/{campaignId}/handovers"] = "InputHandovers_Create",
        ["post /api/input-handovers/{id}/confirm"] = "InputHandovers_Confirm",
        ["get /api/units"] = "Units_GetPaged",
        ["get /api/units/{id}"] = "Units_GetById",
        ["post /api/units"] = "Units_Create",
        ["put /api/units/{id}"] = "Units_Update",
        ["put /api/units/{id}/status"] = "Units_UpdateStatus",
        ["post /api/variety-lifecycles"] = "VarietyLifecycles_Create",
        ["post /api/variety-lifecycles/preview"] = "VarietyLifecycles_Preview",
        ["post /api/variety-lifecycles/extend"] = "VarietyLifecycles_Extend",
        ["put /api/variety-lifecycles/{id}"] = "VarietyLifecycles_Update",
        ["get /api/variety-lifecycles/{id}"] = "VarietyLifecycles_GetById",
        ["get /api/variety-lifecycles/write-mode"] = "VarietyLifecycles_GetWriteMode",
        ["get /api/variety-lifecycles/current"] = "VarietyLifecycles_GetCurrentByVariety",
        ["get /api/variety-lifecycles"] = "VarietyLifecycles_GetPaged",
        ["get /api/variety-lifecycles/{id}/versions"] = "VarietyLifecycles_GetVersions",
        ["get /api/varieties"] = "Varieties_GetPaged",
        ["get /api/varieties/{id}"] = "Varieties_GetById",
        ["post /api/varieties"] = "Varieties_Create",
        ["put /api/varieties/{id}"] = "Varieties_Update",
        ["put /api/varieties/{id}/status"] = "Varieties_UpdateStatus",
        ["get /api/member-orchards"] = "MemberOrchards_GetPaged",
        ["get /api/member-orchards/{id}"] = "MemberOrchards_GetMemberOrchardById",
        ["put /api/member-orchards/{id}"] = "MemberOrchards_UpdateInformation",
        ["put /api/member-orchards/{id}/status"] = "MemberOrchards_UpdateStatus",
        ["post /api/member-orchards-register"] = "MemberOrchards_RegisterMemberOrchard",
        ["get /api/zones/{zoneId}/crop-seasons/compare"] = "CropSeasons_CompareCropSeasons",
        ["get /api/crop-seasons/{cropSeasonId}/production-summary/preview"] = "CropSeasons_GetSeasonProductionSummaryPreview",
        ["post /api/crop-seasons/{cropSeasonId}/production-summary/publish"] = "CropSeasons_PublishSeasonProductionSummary",
        ["get /api/crop-seasons/{cropSeasonId}/production-summary"] = "CropSeasons_GetPublishedSeasonProductionSummary",
        ["post /api/crop-seasons"] = "CropSeasons_Create",
        ["post /api/crop-seasons/{id}/care-plan"] = "CropSeasons_ApplyCarePlan",
        ["post /api/crop-seasons/{id}/care-plan/adjustments"] = "CropSeasons_AdjustCarePlan",
        ["get /api/crop-seasons/{cropSeasonId}/delivery-holds"] = "DeliveryHolds_Get",
        ["post /api/crop-seasons/{cropSeasonId}/delivery-holds"] = "DeliveryHolds_Decide",
        ["get /api/crop-seasons/{cropSeasonId}/operations"] = "SeasonOperations_Read",
        ["post /api/crop-seasons/{cropSeasonId}/operations"] = "SeasonOperations_Record",
        ["get /api/crop-seasons/{id}/care-plan"] = "CropSeasons_GetSeasonalCarePlan",
        ["get /api/crop-seasons/{id}/care-plan/adjustments"] = "CropSeasons_GetCarePlanAdjustments",
        ["post /api/crop-seasons/{id}/stages/{stageId}/reviews"] = "CropSeasons_ReviewStage",
        ["get /api/crop-seasons/{cropSeasonId}/care-schedule"] = "CropSeasons_GetCareSchedule",
        ["get /api/crop-seasons/{id}"] = "CropSeasons_GetById",
        ["get /api/crop-seasons"] = "CropSeasons_GetPaged",
        ["get /api/crop-seasons/technical-options"] = "CropSeasons_TechnicalOptions",
        ["get /api/dashboards/orchard-operational"] = "Dashboards_GetOrchardOperationalDashboard",
        ["get /api/dashboards/orchard-operational/indicators/{indicator}"] = "Dashboards_GetOrchardOperationalIndicator",
        ["get /api/dashboards/cooperative-coordination"] = "Dashboards_GetCooperativeCoordinationDashboard",
        ["get /api/dashboards/cooperative-coordination/indicators/{indicator}"] = "Dashboards_GetCooperativeCoordinationIndicator",
        ["get /api/dashboards/records/{recordType}/{recordId}"] = "Dashboards_GetRecordDetail",
        ["get /api/notifications"] = "Notifications_GetNotifications",
        ["post /api/notifications/{id}/open"] = "Notifications_OpenNotification",

        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview"] = "PlantPositions_PreviewPositions",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = "PlantPositions_ConfigurePositions",
        ["patch /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}"] = "PlantPositions_CorrectPositionCoordinates",
        ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = "PlantPositions_GetPositions",
        ["post /api/orchards/{orchardId}/inventory-items/materials"] = "InventoryItems_CreateLocalMaterial",
        ["post /api/orchards/{orchardId}/inventory-items/tools"] = "InventoryItems_CreateLocalTool",
        ["get /api/care-tasks"] = "CareTasks_GetPaged",
        ["get /api/care-tasks/{id}"] = "CareTasks_GetById",
        ["post /api/care-tasks"] = "CareTasks_CreateRoutine",
        ["put /api/care-tasks/{id}/schedule"] = "CareTasks_Schedule",
        ["put /api/care-tasks/{id}/details"] = "CareTasks_UpdateDetails",
        ["patch /api/care-tasks/{id}/notes"] = "CareTasks_UpdateNotes",
        ["patch /api/care-tasks/{id}/reschedule"] = "CareTasks_Reschedule",
        ["post /api/care-tasks/{id}/cancel"] = "CareTasks_Cancel",
        ["get /api/care-tasks/{id}/photos/{photoId}"] = "CareTasks_GetPhoto",
        ["post /api/care-tasks/{id}/start"] = "CareTasks_Start",
        ["post /api/care-tasks/{id}/photos"] = "CareTasks_UploadPhoto",
        ["post /api/care-tasks/{id}/complete"] = "CareTasks_Complete",
        ["post /api/care-tasks/{id}/rework"] = "CareTasks_Rework",
        ["post /api/care-tasks/{id}/verify"] = "CareTasks_Verify",
        ["post /api/care-tasks/{id}/worker-invitation"] = "CareTasks_CreateOrReturnWorkerInvitation",
        ["get /api/care-tasks/{id}/worker-invitation"] = "CareTasks_GetWorkerInvitation",
        ["post /api/care-tasks/{id}/worker-invitation/revoke"] = "CareTasks_RevokeWorkerInvitation",
        ["get /api/care-tasks/{id}/worker-rejoin-requests"] = "CareTasks_GetWorkerRejoinRequests",
        ["post /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/approve"] = "CareTasks_ApproveWorkerRejoinRequest",
        ["post /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/deny"] = "CareTasks_DenyWorkerRejoinRequest",
        ["post /api/care-tasks/{id}/worker-rejoin-admission-reservations"] = "CareTasks_ReserveWorkerRejoinAdmission",
        ["post /api/worker-portal/bootstrap"] = "WorkerPortal_Bootstrap",
        ["post /api/worker-portal/tasks/{id}/join"] = "WorkerPortal_JoinTask",
        ["post /api/worker-portal/tasks/{id}/rejoin-requests"] = "WorkerPortal_CreateRejoinRequest",
        ["get /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}"] = "WorkerPortal_GetRejoinRequestStatus",
        ["post /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}/redeem"] = "WorkerPortal_RedeemRejoinRequest",
        ["get /api/worker-portal/tasks/{id}"] = "WorkerPortal_GetTaskDetail",
        ["get /api/worker-portal/tasks/{id}/progress-updates"] = "WorkerPortal_GetProgressUpdates",
        ["post /api/worker-portal/tasks/{id}/progress-updates"] = "WorkerPortal_CreateProgressUpdate",
        ["get /api/worker-portal/tasks/{id}/resources"] = "WorkerPortal_GetResources",
        ["get /api/worker-portal/tasks/{id}/target-plants"] = "WorkerPortal_GetTargetPlants",
        ["post /api/worker-portal/tasks/{id}/photos"] = "WorkerPortal_UploadPhoto",
        ["get /api/worker-portal/tasks/{id}/photos/{photoId}"] = "WorkerPortal_GetPhoto",
        ["post /api/worker-portal/tasks/{id}/complete"] = "WorkerPortal_CompleteTask",
        ["get /api/worker-portal/tasks/{id}/completion-history"] = "WorkerPortal_GetCompletionHistory",
        ["get /api/worker-portal/tasks/{id}/current-completion"] = "WorkerPortal_GetCurrentCompletion",
        ["get /api/worker-portal/tasks/{id}/current-completion/photos"] = "WorkerPortal_GetCurrentCompletionPhotos",
        ["get /api/worker-portal/tasks/{id}/current-completion/text-chunks"] = "WorkerPortal_GetCurrentCompletionTextChunks",
        ["get /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/photos"] = "WorkerPortal_GetHistoryCompletionPhotos",
        ["get /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/text-chunks"] = "WorkerPortal_GetHistoryCompletionTextChunks",
        ["post /api/orchards/{orchardId}/inspections"] = "Inspections_Create",
        ["get /api/orchards/{orchardId}/inspections"] = "Inspections_GetPaged",
        ["get /api/orchards/{orchardId}/inspections/{inspectionId}"] = "Inspections_GetById",
        ["post /api/orchards/{orchardId}/findings"] = "Findings_Create",
        ["get /api/orchards/{orchardId}/findings"] = "Findings_GetPaged",
        ["get /api/orchards/{orchardId}/findings/{findingId}"] = "Findings_GetById",
        ["post /api/orchards/{orchardId}/findings/{findingId}/observations"] = "Findings_AddObservation",
        ["post /api/orchards/{orchardId}/findings/{findingId}/resolve"] = "Findings_Resolve",
        ["post /api/orchards/{orchardId}/findings/{findingId}/corrective-tasks"] = "Findings_CreateCorrectiveTask",
        ["post /api/orchards/{orchardId}/findings/{findingId}/photos"] = "Findings_UploadPhoto",
        ["get /api/orchards/{orchardId}/findings/{findingId}/photos/{photoId}"] = "Findings_GetPhoto",
        ["post /api/fruit-types/by-name"] = "FruitTypes_CreateByName",
        ["get /api/fruit-types/name-options"] = "FruitTypes_GetNameOptions",
        ["get /api/orchards/{orchardId}/zones/name-options"] = "Orchards_GetZoneNameOptions",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/by-name"] = "PlantingRows_CreateByName",
        ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/name-options"] = "PlantingRows_GetNameOptions",
        ["post /api/units/by-name"] = "Units_CreateByName",
        ["get /api/units/name-options"] = "Units_GetNameOptions",
        ["post /api/varieties/by-name"] = "Varieties_CreateByName",
        ["get /api/varieties/name-options"] = "Varieties_GetNameOptions",
        ["post /api/orchards/{orchardId}/relocate"] = "Orchards_RelocateOrchard",
        ["post /api/orchards/{orchardId}/versions"] = "Orchards_CreateLayoutVersion",
        ["get /api/orchards/{orchardId}/versions"] = "Orchards_GetLayoutVersions",
        ["get /api/orchards/{orchardId}/versions/{versionId}"] = "Orchards_GetLayoutVersionById",
        ["patch /api/orchards/{orchardId}/versions/{versionId}"] = "Orchards_UpdateLayoutVersion",
        ["delete /api/orchards/{orchardId}/versions/{versionId}"] = "Orchards_DeleteLayoutVersion",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview"] = "PlantingRows_PreviewAutoGenerateLayout",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate"] = "PlantingRows_AutoGenerateLayout",
        ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version"] = "PlantingRows_CopyLayoutFromVersion",
        ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = "PlantPositions_ClearRowPositions",
        ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}"] = "PlantPositions_DeletePosition",
        ["post /api/variety-lifecycles/{id}/acknowledge-adoption"] = "VarietyLifecycles_AcknowledgeAdoption",
        ["get /api/variety-lifecycles/exceptions"] = "VarietyLifecycles_GetExceptions",
        ["post /api/variety-lifecycles/exceptions/{adjustmentId}/review"] = "VarietyLifecycles_ReviewException",
        ["get /api/reports/protocol-compliance"] = "Reports_GetProtocolCompliance",
        ["get /api/reports/protocol-compliance/orchards/{orchardId}"] = "Reports_GetOrchardProtocolComplianceDetail",
        ["get /api/crop-seasons/{cropSeasonId}/phi-evidence"] = "PhiEvidence_GetList",
        ["post /api/crop-seasons/{cropSeasonId}/phi-evidence"] = "PhiEvidence_Submit",
        ["get /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}"] = "PhiEvidence_GetById",
        ["put /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}"] = "PhiEvidence_Correct",
        ["post /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}/reviews"] = "PhiEvidence_Review"
    };

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private async Task<JsonDocument> GetOpenApiDocumentAsync()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var content = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(content);
    }

    [Test]
    public async Task LiveOpenApi_PathsAndComponentsMatchGeneratedSnapshot()
    {
        using var live = await GetOpenApiDocumentAsync();
        var snapshotPath = Path.Combine(AppContext.BaseDirectory, "openapi.json");
        await using var stream = File.OpenRead(snapshotPath);
        using var snapshot = await JsonDocument.ParseAsync(stream);

        using (Assert.EnterMultipleScope())
        {
            foreach (var section in new[] { "paths", "components" })
            {
                var expected = snapshot.RootElement.GetProperty(section);
                var actual = live.RootElement.GetProperty(section);
                var expectedEntries = expected.EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value);
                var actualEntries = actual.EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value);
                Assert.That(actualEntries.Keys, Is.EquivalentTo(expectedEntries.Keys), section);
                foreach (var (name, entry) in expectedEntries)
                {
                    if (actualEntries.TryGetValue(name, out var liveEntry))
                    {
                        Assert.That(JsonElement.DeepEquals(liveEntry, entry), Is.True, $"Contract drift at {section}/{name}.");
                    }
                }
            }
        }
    }

    [Test]
    public async Task CatalogSchemas_ExcludeLegacyCodesFromPropertiesAndRequiredFields()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        string[] catalogSchemas = ["CreateFruitTypeRequest", "CreateVarietyRequest", "FruitTypeResponse", "VarietyResponse"];
        string[] removed = ["orchardCode", "zoneCode", "rowCode", "varietyCode", "fruitTypeCode"];
        using (Assert.EnterMultipleScope())
        {
            foreach (var schema in schemas.EnumerateObject())
            {
                if (schema.Value.TryGetProperty("properties", out var properties))
                {
                    Assert.That(properties.EnumerateObject().Select(property => property.Name), Has.None.Matches<string>(removed.Contains), schema.Name);
                }
                if (schema.Value.TryGetProperty("required", out var required))
                {
                    Assert.That(required.EnumerateArray().Select(item => item.GetString()), Has.None.Matches<string>(removed.Contains), schema.Name);
                }
            }
            foreach (var name in catalogSchemas)
            {
                var schema = schemas.GetProperty(name);
                Assert.That(schema.GetProperty("properties").TryGetProperty("code", out _), Is.False, name);
                if (schema.TryGetProperty("required", out var required))
                {
                    Assert.That(required.EnumerateArray().Select(item => item.GetString()), Does.Not.Contain("code"), name);
                }
            }
            foreach (var path in new[] { "/api/orchardmap/search", "/api/orchards/{orchardId}/spatial-summary" })
            {
                var parameters = doc.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get").GetProperty("parameters")
                    .EnumerateArray().ToArray();
                Assert.That(parameters.Any(parameter => string.Equals(parameter.GetProperty("name").GetString(),
                    "fruitType", StringComparison.OrdinalIgnoreCase)), Is.False, path);
                var fruitTypeId = parameters.Single(parameter => string.Equals(parameter.GetProperty("name").GetString(),
                    "fruitTypeId", StringComparison.OrdinalIgnoreCase));
                Assert.That(fruitTypeId.GetProperty("in").GetString(), Is.EqualTo("query"), path);
                Assert.That(fruitTypeId.GetProperty("schema").GetProperty("format").GetString(), Is.EqualTo("uuid"), path);
            }
        }
    }

    [Test]
    public async Task LegacyCatalogContract_ExamplesAndValidationMetadata_DoNotExposeRetiredInput()
    {
        const string validationItem = "validationErrorItem";
        const string errorCode = "errorCode";
        (string Code, string Location)[] commonBody =
        [
            ("Common.ValidationFailed", errorCode), ("Common.InvalidInput", validationItem),
            ("Common.InvalidInputType", validationItem), ("Common.InvalidJsonFormat", validationItem), ("Common.Validation", validationItem)
        ];
        (string Code, string Location)[] commonQuery =
        [
            ("Common.ValidationFailed", errorCode), ("Common.InvalidInput", validationItem),
            ("Common.InvalidInputType", validationItem), ("Common.Validation", validationItem), ("Common.FruitType.Unsupported", validationItem)
        ];
        string[] orchardFields =
        [
            "MemberOrchard.TargetOwnerId.Required", "MemberOrchard.OrchardName.Required", "MemberOrchard.OrchardName.TooLong",
            "MemberOrchard.OrchardName.InvalidUnicode", "MemberOrchard.Address.Required", "MemberOrchard.Address.TooLong",
            "MemberOrchard.ApproximateArea.OutOfRange", "MemberOrchard.ContactInformation.TooLong"
        ];
        string[] zoneFields =
        [
            "Zone.OrchardId.Required", "Zone.ZoneName.Required", "Zone.ZoneName.TooLong", "Zone.ZoneName.InvalidUnicode",
            "Zone.ZonePolygon.Required", "Zone.ZonePolygon.InvalidFormat"
        ];
        string[] rowFields =
        [
            "PlantingRow.OrchardId.Required", "PlantingRow.ZoneId.Required", "PlantingRow.RowName.Required", "PlantingRow.RowName.TooLong",
            "PlantingRow.RowName.InvalidUnicode", "PlantingRow.RowLineGeometry.Required", "PlantingRow.RowLineGeometry.InvalidFormat"
        ];
        string[] fruitFields = ["FruitType.Name.Required", "FruitType.Name.TooLong", "FruitType.Name.InvalidUnicode", "FruitType.Description.TooLong"];
        string[] varietyFields =
        [
            "Variety.FruitTypeId.Required", "Variety.Name.Required", "Variety.Name.TooLong", "Variety.Name.InvalidUnicode", "Variety.Description.TooLong"
        ];
        string[] searchFields =
        [
            "Common.SearchTerm.TooLong", "OrchardMap.LifecycleStatuses.InvalidValue",
            "OrchardMap.ObjectTypes.InvalidValue", "OrchardMap.SearchTerm.Required"
        ];
        (string Path, string[] Fields, string[] BusinessErrors)[] createOperations =
        [
            ("/api/member-orchards-register", orchardFields, []),
            ("/api/orchards/{orchardId}/zones", zoneFields, ["Zone.NotWithinOrchardBoundary"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows", rowFields, ["PlantingRow.InvalidGeometry", "PlantingRow.NotWithinZonePolygon"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/by-name", rowFields, ["PlantingRow.InvalidGeometry", "PlantingRow.NotWithinZonePolygon"]),
            ("/api/fruit-types", fruitFields, []),
            ("/api/fruit-types/by-name", fruitFields, []),
            ("/api/varieties", varietyFields, []),
            ("/api/varieties/by-name", varietyFields, [])
        ];

        using var live = await GetOpenApiDocumentAsync();
        await using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "openapi.json"));
        using var snapshot = await JsonDocument.ParseAsync(stream);
        using (Assert.EnterMultipleScope())
        {
            foreach (var (document, label) in new[] { (live, "live"), (snapshot, "snapshot") })
            {
                var paths = document.RootElement.GetProperty("paths");
                foreach (var (path, fields, businessErrors) in createOperations)
                {
                    var expected = commonBody.Concat(fields.Select(code => (code, validationItem)))
                        .Concat(businessErrors.Select(code => (code, errorCode)));
                    AssertValidationMetadata(paths, path, "post", expected, label);
                }

                AssertValidationMetadata(paths, "/api/orchardmap/search", "get",
                    commonQuery.Concat(searchFields.Select(code => (code, validationItem))), label);
                AssertValidationMetadata(paths, "/api/orchards/{orchardId}/spatial-summary", "get", commonQuery, label);
                AssertExamplesDoNotExposeLegacyCodes(document.RootElement, label);
            }
        }
    }

    private static void AssertValidationMetadata(JsonElement paths, string path, string method,
        IEnumerable<(string Code, string Location)> expected, string label)
    {
        var response = paths.GetProperty(path).GetProperty(method).GetProperty("responses").GetProperty("400");
        var actual = response.GetProperty("x-error-codes").EnumerateArray()
            .Select(item => (item.GetProperty("code").GetString(), item.GetProperty("location").GetString()));
        Assert.That(actual, Is.EquivalentTo(expected), $"{label} {method} {path} 400 error tuples");
    }

    private static void AssertExamplesDoNotExposeLegacyCodes(JsonElement document, string label)
    {
        string[] namedFields = ["orchardCode", "zoneCode", "rowCode", "fruitTypeCode", "varietyCode"];
        string[] catalogSchemas = ["CreateFruitTypeRequest", "CreateFruitTypeByNameRequest", "CreateVarietyRequest", "CreateVarietyByNameRequest",
            "FruitTypeResponse", "FruitTypeNameOptionResponse", "VarietyResponse", "VarietyNameOptionResponse"];
        var generatedCode = new Regex(@"\b(?:BRIDGED_|ZN-|ROW_|FRUIT_|VARIETY_)[0-9a-f]{32}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var schemas = document.GetProperty("components").GetProperty("schemas");
        foreach (var schema in schemas.EnumerateObject())
        {
            Visit(schema.Value, $"{label}/components/schemas/{schema.Name}", catalogSchemas.Contains(schema.Name), rejectFruitTypeAlias: false);
        }

        foreach (var path in document.GetProperty("paths").EnumerateObject())
        {
            var catalog = path.Name.StartsWith("/api/fruit-types", StringComparison.Ordinal) ||
                path.Name.StartsWith("/api/varieties", StringComparison.Ordinal);
            var spatial = path.Name is "/api/orchardmap/search" or "/api/orchards/{orchardId}/spatial-summary";
            Visit(path.Value, $"{label}{path.Name}", catalog, spatial);
        }

        void Visit(JsonElement node, string location, bool rejectCode, bool rejectFruitTypeAlias)
        {
            if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in node.EnumerateArray())
                {
                    Visit(item, location, rejectCode, rejectFruitTypeAlias);
                }
            }
            else if (node.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in node.EnumerateObject())
                {
                    var child = $"{location}/{property.Name}";
                    if (property.Name is "example" or "examples")
                    {
                        InspectSample(property.Value, child, rejectCode, rejectFruitTypeAlias);
                    }
                    else
                    {
                        // ProblemDetails keeps validationErrors[].code and may name the retired query as an error field.
                        var isErrorResponse = property.Name.Length == 3 && property.Name[0] is '4' or '5' &&
                            int.TryParse(property.Name, out _);
                        Visit(property.Value, child, rejectCode && !isErrorResponse, rejectFruitTypeAlias && !isErrorResponse);
                    }
                }
            }
        }

        void InspectSample(JsonElement sample, string location, bool rejectCode, bool rejectFruitTypeAlias)
        {
            if (sample.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in sample.EnumerateArray())
                {
                    InspectSample(item, location, rejectCode, rejectFruitTypeAlias);
                }
            }
            else if (sample.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in sample.EnumerateObject())
                {
                    var child = $"{location}/{property.Name}";
                    Assert.That(namedFields.Contains(property.Name, StringComparer.OrdinalIgnoreCase) ||
                        (rejectCode && property.Name == "code") || (rejectFruitTypeAlias && property.Name == "fruitType"), Is.False, child);
                    InspectSample(property.Value, child, rejectCode, rejectFruitTypeAlias);
                }
            }
            else if (sample.ValueKind == JsonValueKind.String)
            {
                Assert.That(generatedCode.IsMatch(sample.GetString()!), Is.False, location);
            }
        }
    }

    [Test]
    public async Task ProblemDetailsSchema_ShouldContainExtendedProperties()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.That(schemas.TryGetProperty("ProblemDetails", out var pdSchema), Is.True, "ProblemDetails schema must exist in components.schemas");
        var properties = pdSchema.GetProperty("properties");

        Assert.Multiple(() =>
        {
            Assert.That(properties.TryGetProperty("errorCode", out var errorCodeProp), Is.True, "ProblemDetails must declare 'errorCode'");
            Assert.That(errorCodeProp.GetProperty("type").GetString(), Is.EqualTo("string"));

            Assert.That(properties.TryGetProperty("traceId", out var traceIdProp), Is.True, "ProblemDetails must declare 'traceId'");
            Assert.That(traceIdProp.GetProperty("type").GetString(), Is.EqualTo("string"));

            Assert.That(properties.TryGetProperty("errors", out var errorsProp), Is.True, "ProblemDetails must declare 'errors'");
            Assert.That(errorsProp.GetProperty("type").GetString(), Is.EqualTo("object"));
            Assert.That(errorsProp.TryGetProperty("additionalProperties", out var errorsAddProps), Is.True, "errors must declare 'additionalProperties'");
            Assert.That(errorsAddProps.GetProperty("type").GetString(), Is.EqualTo("array"));
            Assert.That(errorsAddProps.TryGetProperty("items", out var errorsItems), Is.True, "errors.additionalProperties must declare 'items'");
            Assert.That(errorsItems.GetProperty("type").GetString(), Is.EqualTo("string"));

            Assert.That(properties.TryGetProperty("validationErrors", out var valErrorsProp), Is.True, "ProblemDetails must declare 'validationErrors'");
            Assert.That(valErrorsProp.GetProperty("type").GetString(), Is.EqualTo("array"));
            Assert.That(valErrorsProp.TryGetProperty("items", out var valErrorsItems), Is.True, "validationErrors must declare 'items'");
            Assert.That(valErrorsItems.GetProperty("type").GetString(), Is.EqualTo("object"));
            Assert.That(valErrorsItems.TryGetProperty("properties", out var valItemProps), Is.True, "validationErrors.items must declare 'properties'");

            Assert.That(valItemProps.TryGetProperty("field", out var fieldProp), Is.True, "validationErrors.items must declare 'field'");
            Assert.That(fieldProp.GetProperty("type").GetString(), Is.EqualTo("string"));

            Assert.That(valItemProps.TryGetProperty("code", out var codeProp), Is.True, "validationErrors.items must declare 'code'");
            Assert.That(codeProp.GetProperty("type").GetString(), Is.EqualTo("string"));

            Assert.That(valItemProps.TryGetProperty("message", out var messageProp), Is.True, "validationErrors.items must declare 'message'");
            Assert.That(messageProp.GetProperty("type").GetString(), Is.EqualTo("string"));
        });
    }

    [Test]
    public async Task ErrorResponses_ShouldDeclareOnlyProblemJsonMediaTypeAndProblemDetailsSchema()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);
        var count = OpenApiContractValidator.GetErrorResponseCount(doc.RootElement);

        Assert.Multiple(() =>
        {
            Assert.That(violations, Is.Empty, "Error responses must strictly follow RFC 9457 ProblemDetails schema and media type");
            Assert.That(count, Is.GreaterThan(0), "There must be at least one 4xx/5xx response evaluated");
        });
    }

    [Test]
    public async Task RequestBody_ShouldDeclareOnlyApplicationJson()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement);
        var count = OpenApiContractValidator.GetRequestBodyCount(doc.RootElement);

        Assert.Multiple(() =>
        {
            Assert.That(violations, Is.Empty, "Request bodies must declare exactly application/json with valid schema and required: true");
            Assert.That(count, Is.EqualTo(OpenApiContractValidator.ContractMatrix.Values.Count(operation => operation.HasRequestBody)),
                "Request body count must match the expected contract matrix");
        });
    }

    [Test]
    public async Task SuccessResponsesWithBody_ShouldDeclareOnlyApplicationJson()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement);
        var count = OpenApiContractValidator.GetSuccessResponseWithBodyCount(doc.RootElement);

        Assert.Multiple(() =>
        {
            Assert.That(violations, Is.Empty, "2xx success responses with body must declare application/json, and empty responses must not declare content");
            Assert.That(count, Is.EqualTo(OpenApiContractValidator.GetExpectedSuccessResponseWithBodyCount()),
                "Success response body count must match the expected contract matrix");
        });
    }

    [Test]
    public async Task AllOperations_ShouldMatchExpectedContractMatrix()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var operationViolations = OpenApiContractValidator.GetOperationViolations(doc.RootElement);
        var statusCodeViolations = OpenApiContractValidator.GetSuccessStatusCodeViolations(doc.RootElement);

        Assert.Multiple(() =>
        {
            Assert.That(operationViolations, Is.Empty, "OpenAPI operations must match the expected contract matrix bidirectionally");
            Assert.That(statusCodeViolations, Is.Empty, "OpenAPI operations must declare exact success status codes per contract matrix");
        });
    }

    [Test]
    public async Task AllOperations_ShouldHaveUniqueOperationIdMatchingControllerActionPattern()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        var actualOperationIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var key = $"{operation.Name} {path.Name}";
                Assert.That(operation.Value.TryGetProperty("operationId", out var opIdProp), Is.True, $"{key} must have operationId");
                var opId = opIdProp.GetString();
                Assert.That(string.IsNullOrEmpty(opId), Is.False, $"{key} operationId must not be empty");
                Assert.That(_operationIdRegex.IsMatch(opId!), Is.True, $"operationId '{opId}' must match {{Controller}}_{{Action}}");
                actualOperationIds[key] = opId!;
            }
        }

        Assert.That(actualOperationIds, Has.Count.EqualTo(_expectedOperationIds.Count));
        Assert.That(actualOperationIds.Values.Distinct().Count(), Is.EqualTo(_expectedOperationIds.Count), "All operationIds must be unique across the API");
        Assert.That(_expectedOperationIds.Keys, Is.EquivalentTo(OpenApiContractValidator.ContractMatrix.Keys),
            "ExpectedOperationIds must match ContractMatrix keys exactly");

        Assert.Multiple(() =>
        {
            foreach (var (key, expectedOpId) in _expectedOperationIds)
            {
                Assert.That(actualOperationIds.TryGetValue(key, out var actualOpId), Is.True, $"Operation '{key}' must exist in openapi.json");
                Assert.That(actualOpId, Is.EqualTo(expectedOpId), $"Operation '{key}' must have operationId '{expectedOpId}'");
            }
        });
    }

    [Test]
    public async Task IntegerSchemas_ShouldNotContainStringType()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var root = doc.RootElement;

        var integerSchemasWithOtherTypes = new List<string>();

        if (root.TryGetProperty("components", out var components) &&
            components.TryGetProperty("schemas", out var schemas))
        {
            foreach (var schema in schemas.EnumerateObject())
            {
                CheckSchemaForIntegerString(schema.Name, schema.Value, integerSchemasWithOtherTypes);

                if (schema.Value.TryGetProperty("properties", out var properties))
                {
                    foreach (var prop in properties.EnumerateObject())
                    {
                        CheckSchemaForIntegerString($"{schema.Name}.{prop.Name}", prop.Value, integerSchemasWithOtherTypes);
                    }
                }
            }
        }

        if (root.TryGetProperty("paths", out var paths))
        {
            foreach (var path in paths.EnumerateObject())
            {
                foreach (var operation in path.Value.EnumerateObject())
                {
                    if (operation.Value.TryGetProperty("parameters", out var parameters))
                    {
                        foreach (var param in parameters.EnumerateArray())
                        {
                            var paramName = param.GetProperty("name").GetString() ?? "unknown";
                            if (param.TryGetProperty("schema", out var paramSchema))
                            {
                                CheckSchemaForIntegerString($"Param {paramName}", paramSchema, integerSchemasWithOtherTypes);
                            }
                        }
                    }
                }
            }
        }

        Assert.That(integerSchemasWithOtherTypes, Is.Empty, $"Found integer schemas containing string: {string.Join(", ", integerSchemasWithOtherTypes)}");
    }

    [Test]
    public async Task ZoneMapApiEvolution_OpenApiContract_ExposesGetAllZonesAndCreatesByName()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var schemas = root.GetProperty("components").GetProperty("schemas");

        Assert.That(paths.TryGetProperty("/api/orchards/{orchardId}/zones/all", out var allZonesPath), Is.True);
        Assert.That(allZonesPath.TryGetProperty("get", out var getAllZonesOp), Is.True);

        var responses = getAllZonesOp.GetProperty("responses");
        Assert.Multiple(() =>
        {
            Assert.That(getAllZonesOp.GetProperty("operationId").GetString(), Is.EqualTo("Orchards_GetAllZones"));
            Assert.That(responses.TryGetProperty("200", out _), Is.True);
            Assert.That(responses.TryGetProperty("400", out _), Is.True);
            Assert.That(responses.TryGetProperty("401", out _), Is.True);
            Assert.That(responses.TryGetProperty("403", out _), Is.True);
            Assert.That(responses.TryGetProperty("404", out _), Is.True);
            Assert.That(responses.TryGetProperty("409", out _), Is.True);
        });

        Assert.That(schemas.TryGetProperty("ZoneMapListResponse", out var zoneMapListSchema), Is.True);
        var zoneMapListProps = zoneMapListSchema.GetProperty("properties");
        Assert.Multiple(() =>
        {
            Assert.That(zoneMapListProps.TryGetProperty("items", out var itemsProp), Is.True);
            Assert.That(itemsProp.GetProperty("type").GetString(), Is.EqualTo("array"));
            Assert.That(zoneMapListProps.TryGetProperty("metadata", out _), Is.False,
                "ZoneMapListResponse must be a flat list envelope without pagination metadata.");
        });

        Assert.That(schemas.TryGetProperty("CreateZoneRequest", out var createZoneRequestSchema), Is.True);
        var createZoneProps = createZoneRequestSchema.GetProperty("properties");
        Assert.That(createZoneProps.TryGetProperty("zoneCode", out _), Is.False);
        Assert.That(createZoneProps.TryGetProperty("zoneName", out _), Is.True);

        if (createZoneRequestSchema.TryGetProperty("required", out var requiredProp))
        {
            var requiredFields = requiredProp.EnumerateArray().Select(x => x.GetString()).ToList();
            Assert.That(requiredFields, Does.Not.Contain("zoneCode"),
                "CreateZoneRequest.zoneCode must not be in required array in openapi.json.");
        }
    }

    [Test]
    public async Task WorkerPortalOpenApiContract_ShouldExposeHistoryRowVersionHeadersAndMultipartBinaryContracts()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        string[] projectionRoutes =
        [
            "/api/worker-portal/tasks/{id}/completion-history",
            "/api/worker-portal/tasks/{id}/current-completion",
            "/api/worker-portal/tasks/{id}/current-completion/photos",
            "/api/worker-portal/tasks/{id}/current-completion/text-chunks",
            "/api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/photos",
            "/api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/text-chunks"
        ];

        Assert.Multiple(() =>
        {
            foreach (var route in projectionRoutes)
            {
                var headers = paths.GetProperty(route)
                    .GetProperty("get")
                    .GetProperty("responses")
                    .GetProperty("200")
                    .GetProperty("headers");

                Assert.That(headers.TryGetProperty("X-History-RowVersion", out var hdr), Is.True,
                    $"{route} must declare X-History-RowVersion response header.");
                Assert.That(hdr.GetProperty("required").GetBoolean(), Is.True);
                Assert.That(hdr.GetProperty("schema").GetProperty("type").GetString(), Is.EqualTo("string"));
                Assert.That(hdr.GetProperty("schema").GetProperty("format").GetString(), Is.EqualTo("byte"));
            }

            var uploadSchema = paths.GetProperty("/api/worker-portal/tasks/{id}/photos")
                .GetProperty("post")
                .GetProperty("requestBody")
                .GetProperty("content")
                .GetProperty("multipart/form-data")
                .GetProperty("schema");
            Assert.That(uploadSchema.GetProperty("properties").GetProperty("file").GetProperty("format").GetString(), Is.EqualTo("binary"));

            var downloadContent = paths.GetProperty("/api/worker-portal/tasks/{id}/photos/{photoId}")
                .GetProperty("get")
                .GetProperty("responses")
                .GetProperty("200")
                .GetProperty("content");
            Assert.That(downloadContent.TryGetProperty("image/jpeg", out _), Is.True);
            Assert.That(downloadContent.TryGetProperty("image/png", out _), Is.True);
            Assert.That(downloadContent.TryGetProperty("image/webp", out _), Is.True);
        });
    }

    [Test]
    public async Task GetAllZones_WhenMalformedGuidRoute_Returns404ProblemDetailsWithEndpointNotFoundCode()
    {
        var response = await _client.GetAsync("/api/orchards/not-a-valid-guid/zones/all");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(404));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.EndpointNotFound"));
            Assert.That(root.TryGetProperty("traceId", out _), Is.True);
        });
    }

    [Test]
    public async Task CreateZone_WhenObsoleteZoneCodeHasUnexpectedType_StillChecksOrchardOwnership()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = new StringContent(
            """
            {
              "zoneCode": 12345,
              "zoneName": "Khu Sai Kieu Du Lieu",
              "zonePolygon": {
                "type": "Polygon",
                "coordinates": [[[105.71, 10.01], [105.73, 10.01], [105.73, 10.03], [105.71, 10.03], [105.71, 10.01]]]
              }
            }
            """,
            Encoding.UTF8,
            "application/json");

        using var response = await _client.PostAsync($"/api/orchards/{Guid.NewGuid()}/zones", content);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(404));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFound"));
            Assert.That(root.GetProperty("traceId").GetString(), Is.Not.Empty);
        });
    }

    private static void CheckSchemaForIntegerString(string location, JsonElement schema, List<string> violations)
    {
        if (!schema.TryGetProperty("type", out var typeProp))
        {
            return;
        }

        if (typeProp.ValueKind == JsonValueKind.Array)
        {
            var types = typeProp.EnumerateArray().Select(t => t.GetString()).ToList();
            if (types.Contains("integer") && types.Contains("string"))
            {
                violations.Add($"{location} (types: {string.Join("/", types)})");
            }
        }
    }
}
