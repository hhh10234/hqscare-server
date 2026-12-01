using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;

internal sealed class GetHarvestRecordsQueryValidator : AbstractValidator<GetHarvestRecordsQuery>
{
    public const int MaxPageSize = 100;

    public GetHarvestRecordsQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage($"Page size must be between 1 and {MaxPageSize}.");

        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);
    }
}
