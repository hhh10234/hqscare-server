using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Validation;

public static class OrchardValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Fruit type code exceeds the maximum allowed length.",
        Conditions = "The trimmed fruitType query value exceeds 50 characters.",
        Distinctions = "Field-level validation error for the orchard spatial summary query (UC-044).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FruitTypeTooLong = "Orchard.FruitType.TooLong";

    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard relocation target identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "Orchard.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Target center coordinates are required.",
        Conditions = "TargetCenter object is null or omitted in relocate orchard request.",
        Distinctions = "Field-level validation error for orchard relocation target center.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetCenterRequired = "Orchard.TargetCenter.Required";

    [ValidationCodeMetadata(
        Description = "Target center coordinates format is invalid.",
        Conditions = "TargetCenter coordinates contain NaN or infinity values.",
        Distinctions = "Field-level validation error for coordinate numeric validity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetCenterInvalidFormat = "Orchard.TargetCenter.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Target center longitude is out of range.",
        Conditions = "TargetCenter longitude is outside [-180, 180].",
        Distinctions = "Field-level validation error for WGS84 longitude bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetCenterLongitudeOutOfRange = "Orchard.TargetCenter.LongitudeOutOfRange";

    [ValidationCodeMetadata(
        Description = "Target center latitude is out of range.",
        Conditions = "TargetCenter latitude is outside [-90, 90].",
        Distinctions = "Field-level validation error for WGS84 latitude bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetCenterLatitudeOutOfRange = "Orchard.TargetCenter.LatitudeOutOfRange";

    [ValidationCodeMetadata(
        Description = "Boundary row version token is required.",
        Conditions = "BoundaryRowVersion field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for orchard boundary optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryRowVersionRequired = "Orchard.BoundaryRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Boundary row version token format is invalid.",
        Conditions = "BoundaryRowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for orchard boundary concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryRowVersionInvalidFormat = "Orchard.BoundaryRowVersion.InvalidFormat";
}
