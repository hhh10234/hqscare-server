using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Validation;

public static class CropSeasonComparisonValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Zone identifier cannot be empty.",
        Conditions = "ZoneId route parameter is empty Guid.",
        Distinctions = "Applied to season comparison query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "CropSeason.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Season identifiers parameter is required.",
        Conditions = "Query parameter seasonIds is missing or empty.",
        Distinctions = "Applied to season comparison query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonIdsRequired = "CropSeason.SeasonIds.Required";

    [ValidationCodeMetadata(
        Description = "Each crop season identifier must be non-empty.",
        Conditions = "An element of seasonIds is an empty Guid.",
        Distinctions = "Indexed element validation occurs before ownership lookup; foreign non-empty IDs remain 404.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonIdRequired = "CropSeason.SeasonId.Required";

    [ValidationCodeMetadata(
        Description = "At least two distinct crop seasons are required for comparison.",
        Conditions = "The count of distinct season IDs is less than 2.",
        Distinctions = "Enforces comparison minimum bound per GBR-115.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MinimumSeasonsRequired = "CropSeason.SeasonIds.MinimumSeasonsRequired";

    [ValidationCodeMetadata(
        Description = "Cannot compare more than 20 crop seasons at once.",
        Conditions = "The count of distinct season IDs exceeds 20.",
        Distinctions = "Enforces comparison maximum bound per SPEC 9.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MaximumSeasonsExceeded = "CropSeason.SeasonIds.MaximumSeasonsExceeded";

    [ValidationCodeMetadata(
        Description = "Duplicate crop season identifiers are not allowed in comparison request.",
        Conditions = "Query parameter seasonIds contains duplicate values.",
        Distinctions = "Enforces distinct season IDs per SPEC 9.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DuplicateSeasonsNotAllowed = "CropSeason.SeasonIds.DuplicateSeasonsNotAllowed";
}
