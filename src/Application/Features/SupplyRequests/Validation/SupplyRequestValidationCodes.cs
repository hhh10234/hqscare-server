using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Validation;

public static class SupplyRequestValidationCodes
{
    [ValidationCodeMetadata(Description = "Row version is required.", Conditions = "Token is null or empty.", Distinctions = "Optimistic concurrency input.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "OrchardSupplyRequest.RowVersion.Required";
    [ValidationCodeMetadata(Description = "Row version must contain eight bytes.", Conditions = "Token length differs from SQL rowversion.", Distinctions = "Base64 input decoded before validation.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidValue = "OrchardSupplyRequest.RowVersion.InvalidValue";
    [ValidationCodeMetadata(Description = "Request code is required.", Conditions = "Code is blank.", Distinctions = "Required draft identity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RequestCodeRequired = "OrchardSupplyRequest.RequestCode.Required";
    [ValidationCodeMetadata(Description = "Request code exceeds 50 characters.", Conditions = "Code is too long.", Distinctions = "SQL boundary.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RequestCodeTooLong = "OrchardSupplyRequest.RequestCode.TooLong";
    [ValidationCodeMetadata(Description = "Notes exceed 500 characters.", Conditions = "Notes are too long.", Distinctions = "Optional field SQL boundary.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "OrchardSupplyRequest.Notes.TooLong";
    [ValidationCodeMetadata(Description = "Supply items are required.", Conditions = "Items are empty or null.", Distinctions = "Draft requires item rows.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsRequired = "OrchardSupplyRequest.Items.Required";
    [ValidationCodeMetadata(Description = "Item field is required or outside its bounds.", Conditions = "Item reference, quantity, criteria or date is invalid.", Distinctions = "No rounding/truncation.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsInvalidValue = "OrchardSupplyRequest.Items.InvalidValue";
    [ValidationCodeMetadata(Description = "Response deadline exceeds delivery deadline.", Conditions = "Response deadline is later than delivery.", Distinctions = "Equal date allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResponseDeadlineExceedsDelivery = "SupplyRequestItem.ResponseDeadline.ExceedsDelivery";
    [ValidationCodeMetadata(Description = "Supply request identifier is required.", Conditions = "Request identifier is empty.",
        Distinctions = "Target identifier, not actor identity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "OrchardSupplyRequest.Id.Required";
    [ValidationCodeMetadata(Description = "Supply request status is invalid.", Conditions = "Status is not Draft or Published.",
        Distinctions = "Optional filter; omitted means all visible statuses.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "OrchardSupplyRequest.Status.InvalidValue";
    [ValidationCodeMetadata(Description = "A change or closure reason is required.", Conditions = "Reason is missing, empty or whitespace when changing or closing a published supply request.",
        Distinctions = "Stored trimmed in the change history; not shown to orchard owners.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "OrchardSupplyRequest.Reason.Required";
    [ValidationCodeMetadata(Description = "The change or closure reason must not exceed 500 characters.", Conditions = "Reason exceeds 500 characters.",
        Distinctions = "SQL storage boundary; 500 characters are allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "OrchardSupplyRequest.Reason.TooLong";
}
