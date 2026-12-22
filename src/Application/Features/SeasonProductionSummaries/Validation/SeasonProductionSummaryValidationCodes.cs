using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Validation;

public static class SeasonProductionSummaryValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Crop season identifier cannot be empty.",
        Conditions = "CropSeasonId route parameter is empty Guid.",
        Distinctions = "Applied to production summary commands and queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdRequired = "SeasonProductionSummary.CropSeasonId.Required";
}
