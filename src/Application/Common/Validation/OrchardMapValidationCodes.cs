using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class OrchardMapValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Map layer is not a supported value.",
        Conditions = "A layers item is not one of Boundary, Zones, Rows, Positions.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string LayersInvalidValue = "OrchardMap.Layers.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Minimum longitude is required for an area of interest.",
        Conditions = "Another area-of-interest bound is provided but minLongitude is missing.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MinLongitudeRequired = "OrchardMap.MinLongitude.Required";

    [ValidationCodeMetadata(
        Description = "Minimum latitude is required for an area of interest.",
        Conditions = "Another area-of-interest bound is provided but minLatitude is missing.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MinLatitudeRequired = "OrchardMap.MinLatitude.Required";

    [ValidationCodeMetadata(
        Description = "Maximum longitude is required for an area of interest.",
        Conditions = "Another area-of-interest bound is provided but maxLongitude is missing.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MaxLongitudeRequired = "OrchardMap.MaxLongitude.Required";

    [ValidationCodeMetadata(
        Description = "Maximum latitude is required for an area of interest.",
        Conditions = "Another area-of-interest bound is provided but maxLatitude is missing.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MaxLatitudeRequired = "OrchardMap.MaxLatitude.Required";

    [ValidationCodeMetadata(
        Description = "Minimum longitude is out of range.",
        Conditions = "minLongitude is outside -180 to 180.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MinLongitudeOutOfRange = "OrchardMap.MinLongitude.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Minimum latitude is out of range.",
        Conditions = "minLatitude is outside -90 to 90.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MinLatitudeOutOfRange = "OrchardMap.MinLatitude.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Maximum longitude is out of range.",
        Conditions = "maxLongitude is outside -180 to 180 or is not greater than minLongitude.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MaxLongitudeOutOfRange = "OrchardMap.MaxLongitude.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Maximum latitude is out of range.",
        Conditions = "maxLatitude is outside -90 to 90 or is not greater than minLatitude.",
        Distinctions = "Field-level validation error for the orchard map query (UC-041).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MaxLatitudeOutOfRange = "OrchardMap.MaxLatitude.OutOfRange";
}

