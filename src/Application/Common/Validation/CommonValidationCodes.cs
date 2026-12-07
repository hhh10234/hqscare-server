using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class CommonValidationCodes
{
    [ValidationCodeMetadata(
        Description = "The fruit type code filter is no longer supported. Use fruitTypeId instead.",
        Conditions = "The obsolete fruit type query key is present on orchard search or spatial summary after ownership is verified.",
        Distinctions = "Distinct from an invalid or unknown fruitTypeId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FruitTypeUnsupported = "Common.FruitType.Unsupported";

    [ValidationCodeMetadata(
        Description = "Page is required.",
        Conditions = "The pagination object is null.",
        Distinctions = "Applied to query requests with a required pagination object.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageRequired = "Common.Page.Required";

    [ValidationCodeMetadata(
        Description = "Page number must be greater than or equal to 1 and offset must not overflow.",
        Conditions = "Query parameter pageNumber is less than 1 or causes integer overflow when calculating offset.",
        Distinctions = "Applied to paginated query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageNumberOutOfRange = "Common.PageNumber.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Page size must be between 1 and 100.",
        Conditions = "Query parameter pageSize is less than 1 or greater than 100.",
        Distinctions = "Applied to paginated query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageSizeOutOfRange = "Common.PageSize.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Search term must not exceed 100 characters.",
        Conditions = "Query parameter searchTerm exceeds the maximum length of 100 characters.",
        Distinctions = "Applied to search query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SearchTermTooLong = "Common.SearchTerm.TooLong";

    [ValidationCodeMetadata(
        Description = "Orchard identifier cannot be empty.",
        Conditions = "Route or query parameter orchardId is an empty GUID.",
        Distinctions = "Applied to orchard-scoped route or query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdInvalid = "Common.OrchardId.Invalid";

    [ValidationCodeMetadata(
        Description = "Crop season identifier is invalid.",
        Conditions = "Route or query parameter cropSeasonId is an empty GUID.",
        Distinctions = "Distinct from Common.InvalidInputType (non-GUID syntax in route or query).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdInvalid = "Common.CropSeasonId.Invalid";

    [ValidationCodeMetadata(
        Description = "Zone identifier is invalid.",
        Conditions = "Query parameter zoneId is an empty GUID.",
        Distinctions = "Distinct from Common.InvalidInputType (non-GUID syntax in query).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdInvalid = "Common.ZoneId.Invalid";

    [ValidationCodeMetadata(
        Description = "Stage identifier is invalid.",
        Conditions = "Query parameter stageId is an empty GUID.",
        Distinctions = "Distinct from Common.InvalidInputType (non-GUID syntax in query).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageIdInvalid = "Common.StageId.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection identifier cannot be empty.",
        Conditions = "The route parameter inspectionId is an empty GUID.",
        Distinctions = "Applied to inspection route requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InspectionIdInvalid = "Common.InspectionId.Invalid";

    [ValidationCodeMetadata(
        Description = "Finding identifier cannot be empty.",
        Conditions = "The route parameter findingId is an empty GUID.",
        Distinctions = "Applied to finding route requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FindingIdInvalid = "Common.FindingId.Invalid";

    [ValidationCodeMetadata(
        Description = "Page number must be at least 1.",
        Conditions = "Query parameter pageNumber is less than 1.",
        Distinctions = "Distinct from Common.PageNumber.OutOfRange (integer offset overflow).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageNumberInvalid = "Common.PageNumber.Invalid";

    [ValidationCodeMetadata(
        Description = "Page size must be between 1 and 100.",
        Conditions = "Query parameter pageSize is less than 1 or greater than 100.",
        Distinctions = "Applied to paginated query requests using strict 1..100 bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageSizeInvalid = "Common.PageSize.Invalid";

    [ValidationCodeMetadata(
        Description = "Sort direction is invalid.",
        Conditions = "Query parameter sortDirection is outside Asc and Desc.",
        Distinctions = "Unparsable query text is reported by Common.InvalidInputType during model binding, not by this code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SortDirectionInvalidValue = "Common.SortDirection.InvalidValue";
}
