using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MaterialConsumption.Validation;

public static class MaterialConsumptionValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for the route orchard identifier parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "MaterialConsumption.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Crop season filter is invalid.",
        Conditions = "The cropSeasonId query parameter is an empty GUID.",
        Distinctions = "Field-level validation error for the crop season filter query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdInvalidValue = "MaterialConsumption.CropSeasonId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Zone filter is invalid.",
        Conditions = "The zoneId query parameter is an empty GUID.",
        Distinctions = "Field-level validation error for the zone filter query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdInvalidValue = "MaterialConsumption.ZoneId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Inventory item filter is invalid.",
        Conditions = "The inventoryItemId query parameter is an empty GUID.",
        Distinctions = "Field-level validation error for the inventory item filter query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InventoryItemIdInvalidValue = "MaterialConsumption.InventoryItemId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Start date is out of range.",
        Conditions = "The start date is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for the optional start date query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateOutOfRange = "MaterialConsumption.FromDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "End date is out of range.",
        Conditions = "The end date is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for the optional end date query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateOutOfRange = "MaterialConsumption.ToDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "End date must not be before the start date.",
        Conditions = "Both dates are present and in range and the end date is earlier than the start date.",
        Distinctions = "Field-level validation error comparing the end date with the start date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateBeforeFromDate = "MaterialConsumption.ToDate.BeforeFromDate";
}
