using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HQSCare.Api.IntegrationTests.Endpoints;

public sealed record ExpectedOperationContract(
    string Method,
    string Path,
    bool HasRequestBody,
    int ExpectedSuccessStatusCode,
    bool SuccessHasBody,
    int[]? AllowedSuccessStatusCodes = null,
    string RequestBodyMediaType = "application/json",
    string[]? AllowedSuccessMediaTypes = null,
    string SuccessMediaType = "application/json"
);

internal static class OpenApiContractValidator
{
    public static readonly HashSet<string> HttpMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "get", "put", "post", "delete", "patch", "head", "options", "trace"
    };

    public static readonly IReadOnlyDictionary<string, ExpectedOperationContract> ContractMatrix =
        new Dictionary<string, ExpectedOperationContract>(StringComparer.OrdinalIgnoreCase)
        {
            ["post /api/contract-document-uploads"] = new("post", "/api/contract-document-uploads", true, 201, true, RequestBodyMediaType: "multipart/form-data"),
            ["get /api/contract-document-uploads/{id}"] = new("get", "/api/contract-document-uploads/{id}", false, 200, true),
            ["post /api/output-contracts/{id}/supply-requests"] = new("post", "/api/output-contracts/{id}/supply-requests", true, 201, true),
            ["put /api/supply-requests/{id}"] = new("put", "/api/supply-requests/{id}", true, 200, true),
            ["post /api/supply-requests/{id}/publish"] = new("post", "/api/supply-requests/{id}/publish", true, 200, true),
            ["post /api/supply-requests/{id}/changes"] = new("post", "/api/supply-requests/{id}/changes", true, 200, true),
            ["post /api/supply-requests/{id}/close"] = new("post", "/api/supply-requests/{id}/close", true, 200, true),
            ["post /api/output-contracts/{id}/items/{itemId}/supplementary-requests"] = new("post", "/api/output-contracts/{id}/items/{itemId}/supplementary-requests", true, 201, true),
            ["get /api/supplementary-requests"] = new("get", "/api/supplementary-requests", false, 200, true),
            ["get /api/supplementary-requests/{id}"] = new("get", "/api/supplementary-requests/{id}", false, 200, true),
            ["post /api/orchards/{orchardId}/delivery-lots"] = new("post", "/api/orchards/{orchardId}/delivery-lots", true, 201, true),
            ["get /api/delivery-lots/{id}"] = new("get", "/api/delivery-lots/{id}", false, 200, true),
            ["get /api/delivery-lots"] = new("get", "/api/delivery-lots", false, 200, true),
            ["post /api/delivery-lots/{id}/inspect"] = new("post", "/api/delivery-lots/{id}/inspect", true, 200, true),
            ["put /api/delivery-lots/{id}"] = new("put", "/api/delivery-lots/{id}", true, 200, true),
            ["post /api/delivery-lots/{id}/cancel"] = new("post", "/api/delivery-lots/{id}/cancel", true, 200, true),
            ["post /api/delivery-lots/{id}/inspection-corrections"] = new("post", "/api/delivery-lots/{id}/inspection-corrections", true, 200, true),
            ["post /api/delivery-lots/{id}/receipt"] = new("post", "/api/delivery-lots/{id}/receipt", true, 200, true),
            ["post /api/delivery-lots/{id}/receipt-corrections"] = new("post", "/api/delivery-lots/{id}/receipt-corrections", true, 200, true),
            ["post /api/delivery-lots/{id}/receipt-response"] = new("post", "/api/delivery-lots/{id}/receipt-response", true, 200, true),
            ["get /api/grade-suggestions"] = new("get", "/api/grade-suggestions", false, 200, true),
            ["post /api/supply-requests/{id}/close-registration"] = new("post", "/api/supply-requests/{id}/close-registration", true, 200, true),
            ["get /api/orchards/{orchardId}/allocations"] = new("get", "/api/orchards/{orchardId}/allocations", false, 200, true),
            ["post /api/orchards/{orchardId}/allocations/{id}/response"] = new("post", "/api/orchards/{orchardId}/allocations/{id}/response", true, 200, true),
            ["post /api/orchards/{orchardId}/supplementary-requests/{id}/response"] = new("post", "/api/orchards/{orchardId}/supplementary-requests/{id}/response", true, 200, true),
            ["post /api/orchards/{orchardId}/output-commitments/{id}/adjustment-requests"] = new("post", "/api/orchards/{orchardId}/output-commitments/{id}/adjustment-requests", true, 200, true),
            ["get /api/output-contracts/{id}/adjustment-requests"] = new("get", "/api/output-contracts/{id}/adjustment-requests", false, 200, true),
            ["post /api/commitment-adjustments/{id}/decision"] = new("post", "/api/commitment-adjustments/{id}/decision", true, 200, true),
            ["get /api/care-tasks/{id}/progress-updates"] = new("get", "/api/care-tasks/{id}/progress-updates", false, 200, true),
            ["patch /api/crop-seasons/{id}"] = new("patch", "/api/crop-seasons/{id}", true, 204, false),
            ["put /api/crop-seasons/{id}"] = new("put", "/api/crop-seasons/{id}", true, 204, false),
            ["put /api/crop-seasons/{id}/expected-yield"] = new("put", "/api/crop-seasons/{id}/expected-yield", true, 204, false),
            ["post /api/crop-seasons/{id}/close"] = new("post", "/api/crop-seasons/{id}/close", true, 200, true),
            ["post /api/crop-seasons/{id}/cancel"] = new("post", "/api/crop-seasons/{id}/cancel", true, 204, false),
            ["put /api/orchards/{orchardId}/findings/{findingId}"] = new("put", "/api/orchards/{orchardId}/findings/{findingId}", true, 204, false),
            ["post /api/orchards/{orchardId}/findings/{findingId}/cancel"] = new("post", "/api/orchards/{orchardId}/findings/{findingId}/cancel", true, 204, false),
            ["put /api/input-campaigns/{campaignId}/draft"] = new("put", "/api/input-campaigns/{campaignId}/draft", true, 204, false),
            ["delete /api/input-campaigns/{campaignId}/draft"] = new("delete", "/api/input-campaigns/{campaignId}/draft", true, 204, false),
            ["post /api/input-campaigns/{campaignId}/close-registration"] = new("post", "/api/input-campaigns/{campaignId}/close-registration", true, 204, false),
            ["post /api/input-campaigns/{campaignId}/cancel"] = new("post", "/api/input-campaigns/{campaignId}/cancel", true, 204, false),
            ["put /api/orchards/{orchardId}/inspections/{inspectionId}"] = new("put", "/api/orchards/{orchardId}/inspections/{inspectionId}", true, 204, false),
            ["post /api/orchards/{orchardId}/inventory-items/{itemId}/receipts/{receiptId}/price-correction"] = new("post", "/api/orchards/{orchardId}/inventory-items/{itemId}/receipts/{receiptId}/price-correction", true, 204, false),
            ["delete /api/notifications/{id}"] = new("delete", "/api/notifications/{id}", false, 204, false),
            ["put /api/orchards/{orchardId}/operational-expenses/{expenseId}"] = new("put", "/api/orchards/{orchardId}/operational-expenses/{expenseId}", true, 204, false),
            ["post /api/orchards/{orchardId}/operational-expenses/{expenseId}/void"] = new("post", "/api/orchards/{orchardId}/operational-expenses/{expenseId}/void", true, 204, false),
            ["get /api/output-contracts/{id}/shipment-proposal"] = new("get", "/api/output-contracts/{id}/shipment-proposal", false, 200, true),
            ["get /api/output-contracts/{id}/shipments"] = new("get", "/api/output-contracts/{id}/shipments", false, 200, true),
            ["post /api/output-contracts/{id}/shipments"] = new("post", "/api/output-contracts/{id}/shipments", true, 200, true),
            ["post /api/output-contracts/{id}/shipments/{shipmentId}/returns"] = new("post", "/api/output-contracts/{id}/shipments/{shipmentId}/returns", true, 200, true),
            ["put /api/output-contracts/{id}/items/{itemId}/delivery-schedule"] = new("put", "/api/output-contracts/{id}/items/{itemId}/delivery-schedule", true, 200, true),
            ["get /api/output-contracts/{id}/settlement-statements"] = new("get", "/api/output-contracts/{id}/settlement-statements", false, 200, true),
            ["post /api/output-contracts/{id}/settlement-statements/prepare"] = new("post", "/api/output-contracts/{id}/settlement-statements/prepare", false, 204, false),
            ["put /api/output-contracts/{id}/settlement-statements/{statementId}"] = new("put", "/api/output-contracts/{id}/settlement-statements/{statementId}", true, 200, true),
            ["post /api/output-contracts/{id}/settlement-statements/issue"] = new("post", "/api/output-contracts/{id}/settlement-statements/issue", true, 200, true),
            ["post /api/output-contracts/{id}/settlement-statements/{statementId}/cancel"] = new("post", "/api/output-contracts/{id}/settlement-statements/{statementId}/cancel", true, 200, true),
            ["post /api/output-contracts/{id}/settlement-statements/{statementId}/payment"] = new("post", "/api/output-contracts/{id}/settlement-statements/{statementId}/payment", true, 200, true),
            ["get /api/orchards/{orchardId}/settlement-statements"] = new("get", "/api/orchards/{orchardId}/settlement-statements", false, 200, true),
            ["post /api/orchards/{orchardId}/settlement-statements/{id}/response"] = new("post", "/api/orchards/{orchardId}/settlement-statements/{id}/response", true, 200, true),
            ["get /api/supply-capacity"] = new("get", "/api/supply-capacity", false, 200, true),
            ["put /api/output-contracts/{contractId}/supplementary-requests/{id}"] = new("put", "/api/output-contracts/{contractId}/supplementary-requests/{id}", true, 204, false),
            ["post /api/output-contracts/{contractId}/supplementary-requests/{id}/close"] = new("post", "/api/output-contracts/{contractId}/supplementary-requests/{id}/close", true, 204, false),
            ["delete /api/variety-lifecycles/{id}/draft"] = new("delete", "/api/variety-lifecycles/{id}/draft", true, 204, false),
            ["put /api/output-contracts/{id}"] = new("put", "/api/output-contracts/{id}", true, 200, true),
            ["get /api/output-contracts/{id}/amendments"] = new("get", "/api/output-contracts/{id}/amendments", false, 200, true),
            ["get /api/output-contracts/{id}/allocations"] = new("get", "/api/output-contracts/{id}/allocations", false, 200, true),
            ["put /api/output-contracts/{id}/allocations"] = new("put", "/api/output-contracts/{id}/allocations", true, 200, true),
            ["post /api/output-contracts/{id}/allocations/preview"] = new("post", "/api/output-contracts/{id}/allocations/preview", true, 200, true),
            ["get /api/output-contracts/{id}/commitments"] = new("get", "/api/output-contracts/{id}/commitments", false, 200, true),
            ["get /api/output-contracts/{id}/commitments/summary"] = new("get", "/api/output-contracts/{id}/commitments/summary", false, 200, true),
            ["put /api/orchards/{orchardId}/output-commitments/{id}"] = new("put", "/api/orchards/{orchardId}/output-commitments/{id}", true, 200, true),
            ["post /api/orchards/{orchardId}/output-commitments/{id}/withdraw"] = new("post", "/api/orchards/{orchardId}/output-commitments/{id}/withdraw", true, 200, true),
            ["post /api/orchards/{orchardId}/output-commitments/{id}/reconfirm"] = new("post", "/api/orchards/{orchardId}/output-commitments/{id}/reconfirm", true, 200, true),
            ["post /api/orchards/{orchardId}/output-commitments"] = new("post", "/api/orchards/{orchardId}/output-commitments", true, 201, true),
            ["get /api/orchards/{orchardId}/output-commitments"] = new("get", "/api/orchards/{orchardId}/output-commitments", false, 200, true),
            ["get /api/orchards/{orchardId}/output-commitments/{id}"] = new("get", "/api/orchards/{orchardId}/output-commitments/{id}", false, 200, true),
            ["get /api/supply-requests"] = new("get", "/api/supply-requests", false, 200, true),
            ["get /api/supply-requests/{id}"] = new("get", "/api/supply-requests/{id}", false, 200, true),
            ["post /api/output-contracts"] = new("post", "/api/output-contracts", true, 201, true),
            ["get /api/output-contracts/{id}"] = new("get", "/api/output-contracts/{id}", false, 200, true),
            ["post /api/output-contracts/{id}/complete"] = new("post", "/api/output-contracts/{id}/complete", true, 200, true),
            ["post /api/output-contracts/{id}/close-short"] = new("post", "/api/output-contracts/{id}/close-short", true, 200, true),
            ["post /api/output-contracts/{id}/cancel"] = new("post", "/api/output-contracts/{id}/cancel", true, 200, true),
            ["post /api/output-contracts/{id}/attachments/{attachmentId}/removal"] = new("post", "/api/output-contracts/{id}/attachments/{attachmentId}/removal", true, 204, false),
            ["get /api/output-contracts/{id}/attachments"] = new("get", "/api/output-contracts/{id}/attachments", false, 200, true),
            ["get /api/output-contracts/{id}/attachments/{attachmentId}/content"] = new("get", "/api/output-contracts/{id}/attachments/{attachmentId}/content", false, 200, true, SuccessMediaType: "application/octet-stream"),
            ["get /api/orchards/{orchardId}/supply-contributions"] = new("get", "/api/orchards/{orchardId}/supply-contributions", false, 200, true),
            ["get /api/output-contracts/{id}/fulfillment"] = new("get", "/api/output-contracts/{id}/fulfillment", false, 200, true),
            ["get /api/output-contracts/{id}/fulfillment/summary"] = new("get", "/api/output-contracts/{id}/fulfillment/summary", false, 200, true),
            ["get /api/account/me"] = new("get", "/api/account/me", false, 200, true),
            ["put /api/account/me"] = new("put", "/api/account/me", true, 200, false),
            ["post /api/account/change-password"] = new("post", "/api/account/change-password", true, 200, false),
            ["post /api/account/recovery-email/request"] = new("post", "/api/account/recovery-email/request", true, 200, false),
            ["post /api/account/recovery-email/confirm"] = new("post", "/api/account/recovery-email/confirm", true, 200, false),
            ["post /api/account/email-verification/request"] = new("post", "/api/account/email-verification/request", true, 200, false),
            ["post /api/account/email-verification/confirm"] = new("post", "/api/account/email-verification/confirm", true, 200, false),
            ["post /api/orchard-owners/{id}/reset-access"] = new("post", "/api/orchard-owners/{id}/reset-access", true, 200, false),
            ["post /api/auth/access-reset/confirm"] = new("post", "/api/auth/access-reset/confirm", true, 200, false),
            ["post /api/orchard-owners"] = new("post", "/api/orchard-owners", true, 201, true),
            ["post /api/auth/login"] = new("post", "/api/auth/login", true, 200, true),
            ["post /api/auth/refresh-token"] = new("post", "/api/auth/refresh-token", true, 200, true),
            ["post /api/auth/logout"] = new("post", "/api/auth/logout", true, 200, false),
            ["post /api/auth/password-reset/request"] = new("post", "/api/auth/password-reset/request", true, 202, false),
            ["post /api/auth/password-reset/confirm"] = new("post", "/api/auth/password-reset/confirm", true, 200, false),
            ["get /api/orchard-owners"] = new("get", "/api/orchard-owners", false, 200, true),
            ["get /api/orchard-owners/{id}"] = new("get", "/api/orchard-owners/{id}", false, 200, true),
            ["put /api/orchard-owners/{id}"] = new("put", "/api/orchard-owners/{id}", true, 200, false),
            ["post /api/orchard-owners/{id}/email-change"] = new("post", "/api/orchard-owners/{id}/email-change", true, 200, false),
            ["put /api/orchard-owners/{id}/status"] = new("put", "/api/orchard-owners/{id}/status", true, 200, false),
            ["post /api/orchard-owners/{id}/unlock"] = new("post", "/api/orchard-owners/{id}/unlock", true, 200, false),
            ["get /api/member-orchards/available"] = new("get", "/api/member-orchards/available", false, 200, true),
            ["post /api/plants/{id}/status-changes"] = new("post", "/api/plants/{id}/status-changes", true, 200, false),
            ["post /api/plants/positions/{positionId}/replacements"] = new("post", "/api/plants/positions/{positionId}/replacements", true, 201, true),
            ["get /api/plants/{id}"] = new("get", "/api/plants/{id}", false, 200, true),
            ["put /api/plants/{id}"] = new("put", "/api/plants/{id}", true, 200, true),
            ["get /api/plants/positions/{positionId}/history"] = new("get", "/api/plants/positions/{positionId}/history", false, 200, true),
            ["post /api/orchards/{orchardId}/plants/registrations"] = new("post", "/api/orchards/{orchardId}/plants/registrations", true, 201, true),
            ["get /api/orchardmap"] = new("get", "/api/orchardmap", false, 200, true),
            ["get /api/orchardmap/search"] = new("get", "/api/orchardmap/search", false, 200, true),
            ["get /api/orchards/{orchardId}/boundary"] = new("get", "/api/orchards/{orchardId}/boundary", false, 200, true),
            ["post /api/orchards/{orchardId}/boundary"] = new("post", "/api/orchards/{orchardId}/boundary", true, 200, true),
            ["get /api/orchards/{orchardId}/zones"] = new("get", "/api/orchards/{orchardId}/zones", false, 200, true),
            ["get /api/orchards/{orchardId}/zones/all"] = new("get", "/api/orchards/{orchardId}/zones/all", false, 200, true),
            ["post /api/orchards/{orchardId}/zones"] = new("post", "/api/orchards/{orchardId}/zones", true, 201, true),
            ["get /api/orchards/{orchardId}/zones/{zoneId}"] = new("get", "/api/orchards/{orchardId}/zones/{zoneId}", false, 200, true),
            ["put /api/orchards/{orchardId}/zones/{zoneId}"] = new("put", "/api/orchards/{orchardId}/zones/{zoneId}", true, 200, true),
            ["delete /api/orchards/{orchardId}/zones/{zoneId}"] = new("delete", "/api/orchards/{orchardId}/zones/{zoneId}", false, 200, false),
            ["get /api/orchards/{orchardId}/spatial-summary"] = new("get", "/api/orchards/{orchardId}/spatial-summary", false, 200, true),
            ["get /api/orchards/{orchardId}/care-schedule"] = new("get", "/api/orchards/{orchardId}/care-schedule", false, 200, true),
            ["get /api/orchards/{orchardId}/zones/{zoneId}/rows"] = new("get", "/api/orchards/{orchardId}/zones/{zoneId}/rows", false, 200, true),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows", true, 201, true),
            ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = new("get", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", false, 200, true),
            ["put /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = new("put", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", true, 200, true),
            ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}"] = new("delete", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", false, 200, false),
            ["get /api/crop-catalog/fruit-types"] = new("get", "/api/crop-catalog/fruit-types", false, 200, true),
            ["get /api/crop-catalog/varieties"] = new("get", "/api/crop-catalog/varieties", false, 200, true),
            ["get /api/fruit-types"] = new("get", "/api/fruit-types", false, 200, true),
            ["get /api/fruit-types/{id}"] = new("get", "/api/fruit-types/{id}", false, 200, true),
            ["post /api/fruit-types"] = new("post", "/api/fruit-types", true, 201, true),
            ["put /api/fruit-types/{id}"] = new("put", "/api/fruit-types/{id}", true, 200, false),
            ["put /api/fruit-types/{id}/status"] = new("put", "/api/fruit-types/{id}/status", true, 200, false),
            ["get /api/input-campaigns"] = new("get", "/api/input-campaigns", false, 200, true),
            ["get /api/input-campaigns/{id}"] = new("get", "/api/input-campaigns/{id}", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/items"] = new("get", "/api/input-campaigns/{campaignId}/items", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/my-demands"] = new("get", "/api/input-campaigns/{campaignId}/my-demands", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/demands"] = new("get", "/api/input-campaigns/{campaignId}/demands", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/demand-summary/export"] = new("get", "/api/input-campaigns/{campaignId}/demand-summary/export", false, 200, true, AllowedSuccessMediaTypes: ["text/csv"]),
            ["post /api/input-documents/{targetType}/{targetId}"] = new("post", "/api/input-documents/{targetType}/{targetId}", true, 201, true),
            ["get /api/input-documents/{targetType}/{targetId}"] = new("get", "/api/input-documents/{targetType}/{targetId}", false, 200, true),
            ["get /api/input-documents/{targetType}/{targetId}/{id}"] = new("get", "/api/input-documents/{targetType}/{targetId}/{id}", false, 200, true, AllowedSuccessMediaTypes: ["application/pdf", "image/png", "image/jpeg"]),
            ["get /api/input-campaigns/{campaignId}/demand-summary"] = new("get", "/api/input-campaigns/{campaignId}/demand-summary", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/allocations"] = new("get", "/api/input-campaigns/{campaignId}/allocations", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/supplier-deliveries"] = new("get", "/api/input-campaigns/{campaignId}/supplier-deliveries", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/supplier-deliveries/{id}"] = new("get", "/api/input-campaigns/{campaignId}/supplier-deliveries/{id}", false, 200, true),
            ["get /api/input-campaigns/{campaignId}/supplier-deliveries/{id}/lines"] = new("get", "/api/input-campaigns/{campaignId}/supplier-deliveries/{id}/lines", false, 200, true),
            ["get /api/input-handovers"] = new("get", "/api/input-handovers", false, 200, true),
            ["get /api/input-handovers/{id}"] = new("get", "/api/input-handovers/{id}", false, 200, true),
            ["get /api/input-handovers/{id}/lines"] = new("get", "/api/input-handovers/{id}/lines", false, 200, true),
            ["post /api/input-campaigns"] = new("post", "/api/input-campaigns", true, 201, true),
            ["post /api/input-campaigns/{campaignId}/publish"] = new("post", "/api/input-campaigns/{campaignId}/publish", true, 200, false),
            ["post /api/input-campaigns/{campaignId}/demands"] = new("post", "/api/input-campaigns/{campaignId}/demands", true, 201, true),
            ["put /api/input-campaigns/{campaignId}/demands/{id}"] = new("put", "/api/input-campaigns/{campaignId}/demands/{id}", true, 200, false),
            ["post /api/input-campaigns/{campaignId}/demands/{id}/withdraw"] = new("post", "/api/input-campaigns/{campaignId}/demands/{id}/withdraw", true, 200, false),
            ["post /api/input-campaigns/{campaignId}/confirm-purchase"] = new("post", "/api/input-campaigns/{campaignId}/confirm-purchase", true, 200, false),
            ["put /api/input-campaigns/{campaignId}/allocations"] = new("put", "/api/input-campaigns/{campaignId}/allocations", true, 200, false),
            ["post /api/input-campaigns/{campaignId}/supplier-deliveries"] = new("post", "/api/input-campaigns/{campaignId}/supplier-deliveries", true, 201, true),
            ["post /api/input-campaigns/{campaignId}/handovers"] = new("post", "/api/input-campaigns/{campaignId}/handovers", true, 201, true),
            ["post /api/input-handovers/{id}/confirm"] = new("post", "/api/input-handovers/{id}/confirm", true, 200, false),
            ["get /api/units"] = new("get", "/api/units", false, 200, true),
            ["get /api/units/{id}"] = new("get", "/api/units/{id}", false, 200, true),
            ["post /api/units"] = new("post", "/api/units", true, 201, true),
            ["put /api/units/{id}"] = new("put", "/api/units/{id}", true, 200, false),
            ["put /api/units/{id}/status"] = new("put", "/api/units/{id}/status", true, 200, false),
            ["post /api/variety-lifecycles"] = new("post", "/api/variety-lifecycles", true, 201, true),
            ["post /api/variety-lifecycles/preview"] = new("post", "/api/variety-lifecycles/preview", true, 200, true),
            ["post /api/variety-lifecycles/extend"] = new("post", "/api/variety-lifecycles/extend", true, 200, true),
            ["put /api/variety-lifecycles/{id}"] = new("put", "/api/variety-lifecycles/{id}", true, 200, true),
            ["get /api/variety-lifecycles/{id}"] = new("get", "/api/variety-lifecycles/{id}", false, 200, true),
            ["get /api/variety-lifecycles/write-mode"] = new("get", "/api/variety-lifecycles/write-mode", false, 200, true),
            ["get /api/variety-lifecycles/current"] = new("get", "/api/variety-lifecycles/current", false, 200, true),
            ["get /api/variety-lifecycles"] = new("get", "/api/variety-lifecycles", false, 200, true),
            ["get /api/variety-lifecycles/{id}/versions"] = new("get", "/api/variety-lifecycles/{id}/versions", false, 200, true),
            ["get /api/varieties"] = new("get", "/api/varieties", false, 200, true),
            ["get /api/varieties/{id}"] = new("get", "/api/varieties/{id}", false, 200, true),
            ["post /api/varieties"] = new("post", "/api/varieties", true, 201, true),
            ["put /api/varieties/{id}"] = new("put", "/api/varieties/{id}", true, 200, false),
            ["put /api/varieties/{id}/status"] = new("put", "/api/varieties/{id}/status", true, 200, false),
            ["get /api/member-orchards"] = new("get", "/api/member-orchards", false, 200, true),
            ["get /api/member-orchards/{id}"] = new("get", "/api/member-orchards/{id}", false, 200, true),
            ["put /api/member-orchards/{id}"] = new("put", "/api/member-orchards/{id}", true, 200, false),
            ["put /api/member-orchards/{id}/status"] = new("put", "/api/member-orchards/{id}/status", true, 200, false),
            ["post /api/member-orchards-register"] = new("post", "/api/member-orchards-register", true, 201, true),
            ["get /api/input-products"] = new("get", "/api/input-products", false, 200, true),
            ["get /api/input-products/categories"] = new("get", "/api/input-products/categories", false, 200, true),
            ["get /api/input-products/{id}"] = new("get", "/api/input-products/{id}", false, 200, true),
            ["post /api/input-products"] = new("post", "/api/input-products", true, 201, true),
            ["put /api/input-products/{id}"] = new("put", "/api/input-products/{id}", true, 200, false),
            ["put /api/input-products/{id}/status"] = new("put", "/api/input-products/{id}/status", true, 200, false),
            ["delete /api/input-products/{id}"] = new("delete", "/api/input-products/{id}", false, 200, false),
            ["get /api/orchards/{orchardId}/inventory-items"] = new("get", "/api/orchards/{orchardId}/inventory-items", false, 200, true),
            ["get /api/orchards/{orchardId}/inventory-items/{itemId}"] = new("get", "/api/orchards/{orchardId}/inventory-items/{itemId}", false, 200, true),
            ["get /api/orchards/{orchardId}/inventory-items/{itemId}/movements"] = new("get", "/api/orchards/{orchardId}/inventory-items/{itemId}/movements", false, 200, true),
            ["post /api/orchards/{orchardId}/inventory-items"] = new("post", "/api/orchards/{orchardId}/inventory-items", true, 201, true),
            ["put /api/orchards/{orchardId}/inventory-items/{itemId}"] = new("put", "/api/orchards/{orchardId}/inventory-items/{itemId}", true, 200, false),
            ["put /api/orchards/{orchardId}/inventory-items/{itemId}/status"] = new("put", "/api/orchards/{orchardId}/inventory-items/{itemId}/status", true, 200, false),
            ["post /api/orchards/{orchardId}/inventory-items/{itemId}/receipts"] = new("post", "/api/orchards/{orchardId}/inventory-items/{itemId}/receipts", true, 200, false),
            ["post /api/orchards/{orchardId}/inventory-items/{itemId}/tool-purchases"] = new("post", "/api/orchards/{orchardId}/inventory-items/{itemId}/tool-purchases", true, 200, false),
            ["post /api/orchards/{orchardId}/inventory-items/{itemId}/adjustments"] = new("post", "/api/orchards/{orchardId}/inventory-items/{itemId}/adjustments", true, 200, false),
            ["post /api/orchards/{orchardId}/inventory-items/{itemId}/tool-status-changes"] = new("post", "/api/orchards/{orchardId}/inventory-items/{itemId}/tool-status-changes", true, 200, false),
            ["get /api/orchards/{orchardId}/care-tasks/executed"] = new("get", "/api/orchards/{orchardId}/care-tasks/executed", false, 200, true),
            ["get /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost"] = new("get", "/api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost", false, 200, true),
            ["put /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost"] = new("put", "/api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost", true, 200, false),
            ["get /api/orchards/{orchardId}/operational-expenses"] = new("get", "/api/orchards/{orchardId}/operational-expenses", false, 200, true),
            ["get /api/orchards/{orchardId}/operational-expenses/{expenseId}"] = new("get", "/api/orchards/{orchardId}/operational-expenses/{expenseId}", false, 200, true),
            ["post /api/orchards/{orchardId}/operational-expenses"] = new("post", "/api/orchards/{orchardId}/operational-expenses", true, 201, true),
            ["get /api/orchards/{orchardId}/operational-cost-summary"] = new("get", "/api/orchards/{orchardId}/operational-cost-summary", false, 200, true),
            ["get /api/orchards/{orchardId}/material-consumption"] = new("get", "/api/orchards/{orchardId}/material-consumption", false, 200, true),
            ["get /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades"] = new("get", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades", false, 200, true),
            ["get /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = new("get", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}", false, 200, true),
            ["post /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades"] = new("post", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades", true, 201, true),
            ["put /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = new("put", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}", true, 200, false),
            ["post /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}/retire"] = new("post", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}/retire", true, 200, false),
            ["delete /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}"] = new("delete", "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}", false, 200, false),
            ["get /api/crop-seasons/{cropSeasonId}/harvests"] = new("get", "/api/crop-seasons/{cropSeasonId}/harvests", false, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}"] = new("get", "/api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}", false, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/harvests"] = new("post", "/api/crop-seasons/{cropSeasonId}/harvests", true, 201, true),
            ["put /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}"] = new("put", "/api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}", true, 200, false),
            ["get /api/crop-seasons/{cropSeasonId}/results"] = new("get", "/api/crop-seasons/{cropSeasonId}/results", false, 200, true),
            ["get /api/zones/{zoneId}/crop-seasons/compare"] = new("get", "/api/zones/{zoneId}/crop-seasons/compare", false, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/production-summary/preview"] = new("get", "/api/crop-seasons/{cropSeasonId}/production-summary/preview", false, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/production-summary/publish"] = new("post", "/api/crop-seasons/{cropSeasonId}/production-summary/publish", false, 201, true),
            ["get /api/crop-seasons/{cropSeasonId}/production-summary"] = new("get", "/api/crop-seasons/{cropSeasonId}/production-summary", false, 200, true),
            ["post /api/crop-seasons"] = new("post", "/api/crop-seasons", true, 201, true),
            ["post /api/crop-seasons/{id}/care-plan"] = new("post", "/api/crop-seasons/{id}/care-plan", true, 200, true),
            ["post /api/crop-seasons/{id}/care-plan/adjustments"] = new("post", "/api/crop-seasons/{id}/care-plan/adjustments", true, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/delivery-holds"] = new("get", "/api/crop-seasons/{cropSeasonId}/delivery-holds", false, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/delivery-holds"] = new("post", "/api/crop-seasons/{cropSeasonId}/delivery-holds", true, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/operations"] = new("get", "/api/crop-seasons/{cropSeasonId}/operations", false, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/operations"] = new("post", "/api/crop-seasons/{cropSeasonId}/operations", true, 200, true),
            ["get /api/crop-seasons/{id}/care-plan"] = new("get", "/api/crop-seasons/{id}/care-plan", false, 200, true),
            ["get /api/crop-seasons/{id}/care-plan/adjustments"] = new("get", "/api/crop-seasons/{id}/care-plan/adjustments", false, 200, true),
            ["post /api/crop-seasons/{id}/stages/{stageId}/reviews"] = new("post", "/api/crop-seasons/{id}/stages/{stageId}/reviews", true, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/care-schedule"] = new("get", "/api/crop-seasons/{cropSeasonId}/care-schedule", false, 200, true),
            ["get /api/crop-seasons/{id}"] = new("get", "/api/crop-seasons/{id}", false, 200, true),
            ["get /api/crop-seasons"] = new("get", "/api/crop-seasons", false, 200, true),
            ["get /api/crop-seasons/technical-options"] = new("get", "/api/crop-seasons/technical-options", false, 200, true),
            ["get /api/dashboards/orchard-operational"] = new("get", "/api/dashboards/orchard-operational", false, 200, true),
            ["get /api/dashboards/orchard-operational/indicators/{indicator}"] = new("get", "/api/dashboards/orchard-operational/indicators/{indicator}", false, 200, true),
            ["get /api/dashboards/cooperative-coordination"] = new("get", "/api/dashboards/cooperative-coordination", false, 200, true),
            ["get /api/dashboards/cooperative-coordination/indicators/{indicator}"] = new("get", "/api/dashboards/cooperative-coordination/indicators/{indicator}", false, 200, true),
            ["get /api/dashboards/records/{recordType}/{recordId}"] = new("get", "/api/dashboards/records/{recordType}/{recordId}", false, 200, true),
            ["get /api/notifications"] = new("get", "/api/notifications", false, 200, true),
            ["post /api/notifications/{id}/open"] = new("post", "/api/notifications/{id}/open", false, 200, true),
            ["post /api/orchards/{orchardId}/inventory-items/materials"] = new("post", "/api/orchards/{orchardId}/inventory-items/materials", true, 201, true),
            ["post /api/orchards/{orchardId}/inventory-items/tools"] = new("post", "/api/orchards/{orchardId}/inventory-items/tools", true, 201, true),

            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview", true, 200, true),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions", true, 201, true, [200, 201]),
            ["patch /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}"] = new("patch", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}", true, 200, true),
            ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = new("get", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions", false, 200, true),

            ["get /api/care-tasks"] = new("get", "/api/care-tasks", false, 200, true),
            ["get /api/care-tasks/{id}"] = new("get", "/api/care-tasks/{id}", false, 200, true),
            ["post /api/care-tasks"] = new("post", "/api/care-tasks", true, 201, true),
            ["put /api/care-tasks/{id}/schedule"] = new("put", "/api/care-tasks/{id}/schedule", true, 200, true),
            ["put /api/care-tasks/{id}/details"] = new("put", "/api/care-tasks/{id}/details", true, 200, true),
            ["patch /api/care-tasks/{id}/notes"] = new("patch", "/api/care-tasks/{id}/notes", true, 200, true),
            ["patch /api/care-tasks/{id}/reschedule"] = new("patch", "/api/care-tasks/{id}/reschedule", true, 200, true),
            ["post /api/care-tasks/{id}/cancel"] = new("post", "/api/care-tasks/{id}/cancel", true, 200, true),
            ["get /api/care-tasks/{id}/photos/{photoId}"] = new("get", "/api/care-tasks/{id}/photos/{photoId}", false, 200, true, AllowedSuccessMediaTypes: ["image/jpeg", "image/png", "image/webp"]),
            ["post /api/care-tasks/{id}/start"] = new("post", "/api/care-tasks/{id}/start", true, 200, true),
            ["post /api/care-tasks/{id}/photos"] = new("post", "/api/care-tasks/{id}/photos", true, 201, true, AllowedSuccessStatusCodes: [200, 201], RequestBodyMediaType: "multipart/form-data"),
            ["post /api/care-tasks/{id}/complete"] = new("post", "/api/care-tasks/{id}/complete", true, 200, true),
            ["post /api/care-tasks/{id}/rework"] = new("post", "/api/care-tasks/{id}/rework", true, 200, true),
            ["post /api/care-tasks/{id}/verify"] = new("post", "/api/care-tasks/{id}/verify", true, 200, true),
            ["post /api/care-tasks/{id}/worker-invitation"] = new("post", "/api/care-tasks/{id}/worker-invitation", true, 201, true, [200, 201]),
            ["get /api/care-tasks/{id}/worker-invitation"] = new("get", "/api/care-tasks/{id}/worker-invitation", false, 200, true),
            ["post /api/care-tasks/{id}/worker-invitation/revoke"] = new("post", "/api/care-tasks/{id}/worker-invitation/revoke", true, 200, true),
            ["get /api/care-tasks/{id}/worker-rejoin-requests"] = new("get", "/api/care-tasks/{id}/worker-rejoin-requests", false, 200, true),
            ["post /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/approve"] = new("post", "/api/care-tasks/{id}/worker-rejoin-requests/{requestId}/approve", true, 200, true),
            ["post /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/deny"] = new("post", "/api/care-tasks/{id}/worker-rejoin-requests/{requestId}/deny", true, 200, true),
            ["post /api/care-tasks/{id}/worker-rejoin-admission-reservations"] = new("post", "/api/care-tasks/{id}/worker-rejoin-admission-reservations", true, 200, true),
            ["post /api/worker-portal/bootstrap"] = new("post", "/api/worker-portal/bootstrap", true, 200, true),
            ["post /api/worker-portal/tasks/{id}/join"] = new("post", "/api/worker-portal/tasks/{id}/join", true, 201, true, [200, 201, 202]),
            ["post /api/worker-portal/tasks/{id}/rejoin-requests"] = new("post", "/api/worker-portal/tasks/{id}/rejoin-requests", true, 202, true),
            ["get /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}"] = new("get", "/api/worker-portal/tasks/{id}/rejoin-requests/{requestId}", false, 200, true),
            ["post /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}/redeem"] = new("post", "/api/worker-portal/tasks/{id}/rejoin-requests/{requestId}/redeem", false, 201, true, [200, 201]),
            ["get /api/worker-portal/tasks/{id}"] = new("get", "/api/worker-portal/tasks/{id}", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/progress-updates"] = new("get", "/api/worker-portal/tasks/{id}/progress-updates", false, 200, true),
            ["post /api/worker-portal/tasks/{id}/progress-updates"] = new("post", "/api/worker-portal/tasks/{id}/progress-updates", true, 201, true),
            ["get /api/worker-portal/tasks/{id}/resources"] = new("get", "/api/worker-portal/tasks/{id}/resources", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/target-plants"] = new("get", "/api/worker-portal/tasks/{id}/target-plants", false, 200, true),
            ["post /api/worker-portal/tasks/{id}/photos"] = new("post", "/api/worker-portal/tasks/{id}/photos", true, 201, true, AllowedSuccessStatusCodes: [200, 201], RequestBodyMediaType: "multipart/form-data"),
            ["get /api/worker-portal/tasks/{id}/photos/{photoId}"] = new("get", "/api/worker-portal/tasks/{id}/photos/{photoId}", false, 200, true, AllowedSuccessMediaTypes: ["image/jpeg", "image/png", "image/webp"]),
            ["post /api/worker-portal/tasks/{id}/complete"] = new("post", "/api/worker-portal/tasks/{id}/complete", true, 200, true),
            ["get /api/worker-portal/tasks/{id}/completion-history"] = new("get", "/api/worker-portal/tasks/{id}/completion-history", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/current-completion"] = new("get", "/api/worker-portal/tasks/{id}/current-completion", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/current-completion/photos"] = new("get", "/api/worker-portal/tasks/{id}/current-completion/photos", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/current-completion/text-chunks"] = new("get", "/api/worker-portal/tasks/{id}/current-completion/text-chunks", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/photos"] = new("get", "/api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/photos", false, 200, true),
            ["get /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/text-chunks"] = new("get", "/api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/text-chunks", false, 200, true),
            ["post /api/orchards/{orchardId}/inspections"] = new("post", "/api/orchards/{orchardId}/inspections", true, 201, true),
            ["get /api/orchards/{orchardId}/inspections"] = new("get", "/api/orchards/{orchardId}/inspections", false, 200, true),
            ["get /api/orchards/{orchardId}/inspections/{inspectionId}"] = new("get", "/api/orchards/{orchardId}/inspections/{inspectionId}", false, 200, true),
            ["post /api/orchards/{orchardId}/findings"] = new("post", "/api/orchards/{orchardId}/findings", true, 201, true),
            ["get /api/orchards/{orchardId}/findings"] = new("get", "/api/orchards/{orchardId}/findings", false, 200, true),
            ["get /api/orchards/{orchardId}/findings/{findingId}"] = new("get", "/api/orchards/{orchardId}/findings/{findingId}", false, 200, true),
            ["post /api/orchards/{orchardId}/findings/{findingId}/observations"] = new("post", "/api/orchards/{orchardId}/findings/{findingId}/observations", true, 201, true),
            ["post /api/orchards/{orchardId}/findings/{findingId}/resolve"] = new("post", "/api/orchards/{orchardId}/findings/{findingId}/resolve", true, 200, true),
            ["post /api/orchards/{orchardId}/findings/{findingId}/corrective-tasks"] = new("post", "/api/orchards/{orchardId}/findings/{findingId}/corrective-tasks", true, 201, true),
            ["post /api/orchards/{orchardId}/findings/{findingId}/photos"] = new("post", "/api/orchards/{orchardId}/findings/{findingId}/photos", true, 201, true, AllowedSuccessStatusCodes: [200, 201], RequestBodyMediaType: "multipart/form-data"),
            ["get /api/orchards/{orchardId}/findings/{findingId}/photos/{photoId}"] = new("get", "/api/orchards/{orchardId}/findings/{findingId}/photos/{photoId}", false, 200, true, AllowedSuccessMediaTypes: ["image/jpeg", "image/png", "image/webp"]),
            ["post /api/fruit-types/by-name"] = new("post", "/api/fruit-types/by-name", true, 201, true),
            ["get /api/fruit-types/name-options"] = new("get", "/api/fruit-types/name-options", false, 200, true),
            ["get /api/orchards/{orchardId}/zones/name-options"] = new("get", "/api/orchards/{orchardId}/zones/name-options", false, 200, true),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/by-name"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/by-name", true, 201, true),
            ["get /api/orchards/{orchardId}/zones/{zoneId}/rows/name-options"] = new("get", "/api/orchards/{orchardId}/zones/{zoneId}/rows/name-options", false, 200, true),
            ["post /api/units/by-name"] = new("post", "/api/units/by-name", true, 201, true),
            ["get /api/units/name-options"] = new("get", "/api/units/name-options", false, 200, true),
            ["post /api/varieties/by-name"] = new("post", "/api/varieties/by-name", true, 201, true),
            ["get /api/varieties/name-options"] = new("get", "/api/varieties/name-options", false, 200, true),
            ["post /api/orchards/{orchardId}/relocate"] = new("post", "/api/orchards/{orchardId}/relocate", true, 200, true),
            ["post /api/orchards/{orchardId}/versions"] = new("post", "/api/orchards/{orchardId}/versions", true, 201, true),
            ["get /api/orchards/{orchardId}/versions"] = new("get", "/api/orchards/{orchardId}/versions", false, 200, true),
            ["get /api/orchards/{orchardId}/versions/{versionId}"] = new("get", "/api/orchards/{orchardId}/versions/{versionId}", false, 200, true),
            ["patch /api/orchards/{orchardId}/versions/{versionId}"] = new("patch", "/api/orchards/{orchardId}/versions/{versionId}", true, 200, true),
            ["delete /api/orchards/{orchardId}/versions/{versionId}"] = new("delete", "/api/orchards/{orchardId}/versions/{versionId}", false, 200, false),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview", true, 200, true),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate", true, 201, true),
            ["post /api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version"] = new("post", "/api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version", true, 201, true),
            ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions"] = new("delete", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions", false, 200, true),
            ["delete /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}"] = new("delete", "/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}", false, 200, true),
            ["post /api/variety-lifecycles/{id}/acknowledge-adoption"] = new("post", "/api/variety-lifecycles/{id}/acknowledge-adoption", false, 200, true),
            ["get /api/variety-lifecycles/exceptions"] = new("get", "/api/variety-lifecycles/exceptions", false, 200, true),
            ["post /api/variety-lifecycles/exceptions/{adjustmentId}/review"] = new("post", "/api/variety-lifecycles/exceptions/{adjustmentId}/review", true, 200, true),
            ["get /api/reports/protocol-compliance"] = new("get", "/api/reports/protocol-compliance", false, 200, true),
            ["get /api/reports/protocol-compliance/orchards/{orchardId}"] = new("get", "/api/reports/protocol-compliance/orchards/{orchardId}", false, 200, true),
            ["get /api/crop-seasons/{cropSeasonId}/phi-evidence"] = new("get", "/api/crop-seasons/{cropSeasonId}/phi-evidence", false, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/phi-evidence"] = new("post", "/api/crop-seasons/{cropSeasonId}/phi-evidence", true, 201, true),
            ["get /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}"] = new("get", "/api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}", false, 200, true),
            ["put /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}"] = new("put", "/api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}", true, 200, true),
            ["post /api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}/reviews"] = new("post", "/api/crop-seasons/{cropSeasonId}/phi-evidence/{evidenceId}/reviews", true, 200, true),
        };

    // --- Detector v1 Implementation ---

    public static IReadOnlyList<string> GetOperationViolations(
        JsonElement root,
        IReadOnlyDictionary<string, ExpectedOperationContract>? matrix = null)
    {
        var targetMatrix = matrix ?? ContractMatrix;
        var violations = new List<string>();
        if (!root.TryGetProperty("paths", out var paths))
        {
            violations.Add("Root does not contain 'paths' property");
            return violations;
        }

        var docOperations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var property in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(property.Name))
                {
                    // Ignore path-level metadata like 'parameters', 'summary', 'description', 'servers'
                    continue;
                }

                var operationKey = $"{property.Name.ToLowerInvariant()} {path.Name}";
                docOperations.Add(operationKey);

                if (!targetMatrix.ContainsKey(operationKey))
                {
                    violations.Add($"{operationKey}: exists in OpenAPI document but is missing from contract matrix.");
                }
            }
        }

        foreach (var matrixKey in targetMatrix.Keys)
        {
            if (!docOperations.Contains(matrixKey))
            {
                violations.Add($"{matrixKey}: defined in contract matrix but missing from OpenAPI document.");
            }
        }

        return violations;
    }

    public static IReadOnlyList<string> GetSuccessStatusCodeViolations(
        JsonElement root,
        IReadOnlyDictionary<string, ExpectedOperationContract>? matrix = null)
    {
        var targetMatrix = matrix ?? ContractMatrix;
        var violations = new List<string>();
        if (!root.TryGetProperty("paths", out var paths))
        {
            return violations;
        }

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                var operationKey = $"{operation.Name.ToLowerInvariant()} {path.Name}";
                if (!targetMatrix.TryGetValue(operationKey, out var contract))
                {
                    continue;
                }

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    violations.Add($"{operation.Name} {path.Name}: operation must declare 'responses' object.");
                    continue;
                }

                var successCodes = responses.EnumerateObject()
                    .Where(r => Regex.IsMatch(r.Name, "^2\\d\\d$"))
                    .Select(r => r.Name)
                    .ToList();

                var expectedCodes = contract.AllowedSuccessStatusCodes ?? [contract.ExpectedSuccessStatusCode];
                foreach (var expectedCode in expectedCodes)
                {
                    var expectedCodeStr = expectedCode.ToString(CultureInfo.InvariantCulture);
                    if (!successCodes.Contains(expectedCodeStr))
                    {
                        violations.Add($"{operation.Name} {path.Name}: missing expected success response HTTP {expectedCode}.");
                    }
                }

                foreach (var code in successCodes)
                {
                    if (int.TryParse(code, out var parsedCode) && !expectedCodes.Contains(parsedCode))
                    {
                        violations.Add($"{operation.Name} {path.Name}: unexpected 2xx response HTTP {code} (only HTTP {string.Join(", HTTP ", expectedCodes)} is allowed).");
                    }
                }
            }
        }

        return violations;
    }

    public static IReadOnlyList<string> GetErrorResponseViolations(JsonElement root)
    {
        var violations = new List<string>();
        if (!root.TryGetProperty("paths", out var paths))
        {
            return violations;
        }

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    continue;
                }

                foreach (var response in responses.EnumerateObject())
                {
                    var statusCode = response.Name;
                    if (!Regex.IsMatch(statusCode, "^[45]\\d\\d$"))
                    {
                        continue;
                    }

                    if (!response.Value.TryGetProperty("content", out var content))
                    {
                        violations.Add($"{path.Name} {operation.Name} response {statusCode}: must declare content object.");
                        continue;
                    }

                    var mediaTypes = content.EnumerateObject().Select(c => c.Name).ToList();
                    if (mediaTypes.Count != 1)
                    {
                        violations.Add($"{path.Name} {operation.Name} response {statusCode} must have exactly 1 media type");
                    }
                    else if (mediaTypes[0] != "application/problem+json")
                    {
                        violations.Add($"{path.Name} {operation.Name} response {statusCode} media type must be application/problem+json");
                    }
                    else
                    {
                        var mediaTypeObj = content.GetProperty("application/problem+json");
                        if (!mediaTypeObj.TryGetProperty("schema", out var schema))
                        {
                            violations.Add($"{path.Name} {operation.Name} response {statusCode} must declare schema");
                        }
                        else if (!schema.TryGetProperty("$ref", out var refProp))
                        {
                            violations.Add($"{path.Name} {operation.Name} response {statusCode} schema must declare $ref");
                        }
                        else if (refProp.GetString() != "#/components/schemas/ProblemDetails")
                        {
                            violations.Add($"{path.Name} {operation.Name} response {statusCode} schema $ref must be #/components/schemas/ProblemDetails");
                        }
                    }
                }
            }
        }

        return violations;
    }

    public static IReadOnlyList<string> GetRequestBodyViolations(
        JsonElement root,
        IReadOnlyDictionary<string, ExpectedOperationContract>? matrix = null)
    {
        var targetMatrix = matrix ?? ContractMatrix;
        var violations = new List<string>();
        if (!root.TryGetProperty("paths", out var paths))
        {
            return violations;
        }

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                var operationKey = $"{operation.Name.ToLowerInvariant()} {path.Name}";
                targetMatrix.TryGetValue(operationKey, out var contract);

                var hasRequestBodyProp = operation.Value.TryGetProperty("requestBody", out var requestBody);

                if (contract is not null && !contract.HasRequestBody)
                {
                    if (hasRequestBodyProp)
                    {
                        violations.Add($"{path.Name} {operation.Name}: requestBody must not be declared (contract specifies no request body).");
                    }
                    continue;
                }

                if (contract is not null && contract.HasRequestBody)
                {
                    if (!hasRequestBodyProp)
                    {
                        violations.Add($"{path.Name} {operation.Name}: requestBody is required by contract matrix but missing.");
                        continue;
                    }

                    if (!requestBody.TryGetProperty("required", out var requiredProp) || requiredProp.ValueKind != JsonValueKind.True)
                    {
                        violations.Add($"{path.Name} {operation.Name}: requestBody must have 'required: true'.");
                    }

                    if (!requestBody.TryGetProperty("content", out var content))
                    {
                        violations.Add($"{path.Name} {operation.Name} requestBody: must declare content object.");
                        continue;
                    }

                    var mediaTypes = content.EnumerateObject().Select(c => c.Name).ToList();
                    if (mediaTypes.Count != 1)
                    {
                        violations.Add($"{path.Name} {operation.Name} requestBody must declare exactly 1 media type");
                    }
                    else if (mediaTypes[0] != contract.RequestBodyMediaType)
                    {
                        violations.Add($"{path.Name} {operation.Name} requestBody media type must be {contract.RequestBodyMediaType}");
                    }
                    else
                    {
                        var mediaTypeObj = content.GetProperty(contract.RequestBodyMediaType);
                        if (!mediaTypeObj.TryGetProperty("schema", out _))
                        {
                            violations.Add($"{path.Name} {operation.Name} requestBody must declare schema");
                        }
                    }

                    continue;
                }
                else if (hasRequestBodyProp)
                {
                    // For operations evaluated without a contract or when matrix is omitted
                    if (!requestBody.TryGetProperty("content", out var content))
                    {
                        continue;
                    }

                    var mediaTypes = content.EnumerateObject().Select(c => c.Name).ToList();
                    var expectedMediaType = contract?.RequestBodyMediaType ?? "application/json";
                    if (mediaTypes.Count != 1)
                    {
                        violations.Add($"{path.Name} {operation.Name} requestBody must declare exactly 1 media type");
                    }
                    else if (mediaTypes[0] != expectedMediaType)
                    {
                        violations.Add($"{path.Name} {operation.Name} requestBody media type must be {expectedMediaType}");
                    }
                    else
                    {
                        var mediaTypeObj = content.GetProperty(expectedMediaType);
                        if (!mediaTypeObj.TryGetProperty("schema", out _))
                        {
                            violations.Add($"{path.Name} {operation.Name} requestBody must declare schema");
                        }
                    }
                }
            }
        }

        return violations;
    }

    public static IReadOnlyList<string> GetSuccessResponseViolations(
        JsonElement root,
        IReadOnlyDictionary<string, ExpectedOperationContract>? matrix = null)
    {
        var targetMatrix = matrix ?? ContractMatrix;
        var violations = new List<string>();
        if (!root.TryGetProperty("paths", out var paths))
        {
            return violations;
        }

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                var operationKey = $"{operation.Name.ToLowerInvariant()} {path.Name}";
                targetMatrix.TryGetValue(operationKey, out var contract);

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    continue;
                }

                if (contract is not null)
                {
                    var expectedCodes = contract.AllowedSuccessStatusCodes ?? [contract.ExpectedSuccessStatusCode];
                    foreach (var expectedCode in expectedCodes)
                    {
                        var expectedCodeStr = expectedCode.ToString(CultureInfo.InvariantCulture);
                        if (responses.TryGetProperty(expectedCodeStr, out var expectedResponse))
                        {
                            var hasContent = expectedResponse.TryGetProperty("content", out var content);
                            if (contract.SuccessHasBody)
                            {
                                if (!hasContent)
                                {
                                    violations.Add($"{path.Name} {operation.Name} response {expectedCodeStr}: must declare content object.");
                                }
                                else
                                {
                                    var mediaTypes = content.EnumerateObject().Select(c => c.Name).ToList();
                                    var expectedMediaTypes = contract.AllowedSuccessMediaTypes ?? [contract.SuccessMediaType];
                                    if (mediaTypes.Count != expectedMediaTypes.Length)
                                    {
                                        violations.Add(expectedMediaTypes.Length == 1
                                            ? $"{path.Name} {operation.Name} response {expectedCodeStr} must declare exactly 1 media type"
                                            : $"{path.Name} {operation.Name} response {expectedCodeStr} must declare exactly {expectedMediaTypes.Length} media type(s)");
                                    }
                                    else if (!mediaTypes.OrderBy(m => m, StringComparer.Ordinal).SequenceEqual(expectedMediaTypes.OrderBy(m => m, StringComparer.Ordinal), StringComparer.Ordinal))
                                    {
                                        violations.Add(expectedMediaTypes.Length == 1
                                            ? $"{path.Name} {operation.Name} response {expectedCodeStr} media type must be {expectedMediaTypes[0]}"
                                            : $"{path.Name} {operation.Name} response {expectedCodeStr} media types must be [{string.Join(", ", expectedMediaTypes)}]");
                                    }
                                    else
                                    {
                                        foreach (var mediaType in expectedMediaTypes)
                                        {
                                            var mediaTypeObj = content.GetProperty(mediaType);
                                            if (!mediaTypeObj.TryGetProperty("schema", out _))
                                            {
                                                violations.Add(expectedMediaTypes.Length == 1
                                                    ? $"{path.Name} {operation.Name} response {expectedCodeStr} must declare schema"
                                                    : $"{path.Name} {operation.Name} response {expectedCodeStr} media type '{mediaType}' must declare schema");
                                            }
                                        }
                                    }
                                }
                            }
                            else
                            {
                                if (hasContent)
                                {
                                    violations.Add($"{path.Name} {operation.Name} response {expectedCodeStr}: must not declare content (expected empty body per contract).");
                                }
                            }
                        }
                    }
                }
                else
                {
                    // Fallback when no contract in matrix
                    foreach (var response in responses.EnumerateObject())
                    {
                        var statusCode = response.Name;
                        if (!Regex.IsMatch(statusCode, "^2\\d\\d$") ||
                            !response.Value.TryGetProperty("content", out var content))
                        {
                            continue;
                        }

                        var mediaTypes = content.EnumerateObject().Select(c => c.Name).ToList();
                        if (mediaTypes.Count != 1)
                        {
                            violations.Add($"{path.Name} {operation.Name} response {statusCode} must declare exactly 1 media type");
                        }
                        else if (mediaTypes[0] != "application/json")
                        {
                            violations.Add($"{path.Name} {operation.Name} response {statusCode} media type must be application/json");
                        }
                        else
                        {
                            var mediaTypeObj = content.GetProperty("application/json");
                            if (!mediaTypeObj.TryGetProperty("schema", out _))
                            {
                                violations.Add($"{path.Name} {operation.Name} response {statusCode} must declare schema");
                            }
                        }
                    }
                }
            }
        }

        return violations;
    }

    public static int GetErrorResponseCount(JsonElement root)
    {
        if (!root.TryGetProperty("paths", out var paths))
        {
            return 0;
        }

        var count = 0;
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    continue;
                }

                foreach (var response in responses.EnumerateObject())
                {
                    if (Regex.IsMatch(response.Name, "^[45]\\d\\d$"))
                    {
                        count++;
                    }
                }
            }
        }

        return count;
    }

    public static int GetRequestBodyCount(JsonElement root)
    {
        if (!root.TryGetProperty("paths", out var paths))
        {
            return 0;
        }

        var count = 0;
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                if (operation.Value.TryGetProperty("requestBody", out _))
                {
                    count++;
                }
            }
        }

        return count;
    }

    public static int GetExpectedSuccessResponseWithBodyCount(IReadOnlyDictionary<string, ExpectedOperationContract>? matrix = null)
    {
        var targetMatrix = matrix ?? ContractMatrix;
        return targetMatrix.Values.Sum(operation => operation.SuccessHasBody ? (operation.AllowedSuccessStatusCodes?.Length ?? 1) : 0);
    }

    public static int GetSuccessResponseWithBodyCount(JsonElement root)
    {
        if (!root.TryGetProperty("paths", out var paths))
        {
            return 0;
        }

        var count = 0;
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(operation.Name))
                {
                    continue;
                }

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    continue;
                }

                foreach (var response in responses.EnumerateObject())
                {
                    if (Regex.IsMatch(response.Name, "^2\\d\\d$") && response.Value.TryGetProperty("content", out _))
                    {
                        count++;
                    }
                }
            }
        }

        return count;
    }
}
