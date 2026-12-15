using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;

internal sealed class GetInventoryMovementsQueryValidator : PaginatedQueryValidator<GetInventoryMovementsQuery>
{
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public GetInventoryMovementsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.ItemId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.IdRequired)
            .WithMessage("Inventory item identifier is required.");
        RuleFor(x => x.FromDate)
            .Must(value => !value.HasValue || (value.Value >= MinDate && value.Value <= MaxDate))
            .WithErrorCode(InventoryItemValidationCodes.FromDateOutOfRange)
            .WithMessage("Start date must be between 2000-01-01 and 2100-12-31.");
        RuleFor(x => x.ToDate)
            .Must(value => !value.HasValue || (value.Value >= MinDate && value.Value <= MaxDate))
            .WithErrorCode(InventoryItemValidationCodes.ToDateOutOfRange)
            .WithMessage("End date must be between 2000-01-01 and 2100-12-31.");
        RuleFor(x => x.ToDate)
            .Must((query, value) => value!.Value >= query.FromDate!.Value)
            .WithErrorCode(InventoryItemValidationCodes.ToDateBeforeFromDate)
            .WithMessage("End date must not be before the start date.")
            .When(BothDatesInRange);
    }

    private static bool BothDatesInRange(GetInventoryMovementsQuery query) =>
        query.FromDate is { } from && from >= MinDate && from <= MaxDate &&
        query.ToDate is { } to && to >= MinDate && to <= MaxDate;
}
