using FluentValidation;
using HQSCare.Application.Features.HarvestRecords.Validation;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;

internal sealed class GetHarvestRecordQueryValidator : AbstractValidator<GetHarvestRecordQuery>
{
    public GetHarvestRecordQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.HarvestRecordId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.IdRequired)
            .WithMessage("Harvest record identifier is required.");
    }
}
