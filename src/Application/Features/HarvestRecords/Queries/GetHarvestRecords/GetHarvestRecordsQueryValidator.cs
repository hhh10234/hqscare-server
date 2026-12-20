using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.HarvestRecords.Validation;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;

internal sealed class GetHarvestRecordsQueryValidator : PaginatedQueryValidator<GetHarvestRecordsQuery>
{
    public const int MaxPageSize = PaginationValidationExtensions.DefaultMaxPageSize;

    public GetHarvestRecordsQueryValidator() : base(MaxPageSize)
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired)
            .WithMessage("Crop season identifier is required.");
    }
}
