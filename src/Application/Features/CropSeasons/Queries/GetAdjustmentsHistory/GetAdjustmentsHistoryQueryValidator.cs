using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;

internal sealed class GetAdjustmentsHistoryQueryValidator : AbstractValidator<GetAdjustmentsHistoryQuery>
{
    public GetAdjustmentsHistoryQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.Limit)
            .InclusiveBetween(1, ICropSeasonQueries.MaxHistoryLimit)
            .WithErrorCode(AdjustCarePlanValidationCodes.LimitOutOfRange)
            .WithMessage("History page limit must be between 1 and 50.");

        RuleFor(x => x.Cursor)
            .Must(cursor => AdjustmentHistoryCursor.TryDecode(cursor, out _))
            .WithErrorCode(AdjustCarePlanValidationCodes.CursorInvalidFormat)
            .WithMessage("Pagination cursor format is invalid.")
            .When(x => x.Cursor is not null);
    }
}
