using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MaterialConsumption.Validation;

namespace HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;

internal sealed class GetMaterialConsumptionQueryValidator : PaginatedQueryValidator<GetMaterialConsumptionQuery>
{
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public GetMaterialConsumptionQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(MaterialConsumptionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.CropSeasonId)
            .Must(v => v!.Value != Guid.Empty)
            .When(x => x.CropSeasonId.HasValue)
            .WithErrorCode(MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue)
            .WithMessage("Crop season identifier must not be an empty GUID.");

        RuleFor(x => x.ZoneId)
            .Must(v => v!.Value != Guid.Empty)
            .When(x => x.ZoneId.HasValue)
            .WithErrorCode(MaterialConsumptionValidationCodes.ZoneIdInvalidValue)
            .WithMessage("Zone identifier must not be an empty GUID.");

        RuleFor(x => x.InventoryItemId)
            .Must(v => v!.Value != Guid.Empty)
            .When(x => x.InventoryItemId.HasValue)
            .WithErrorCode(MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue)
            .WithMessage("Inventory item identifier must not be an empty GUID.");

        RuleFor(x => x.FromDate)
            .Must(v => v!.Value >= MinDate && v.Value <= MaxDate)
            .When(x => x.FromDate.HasValue)
            .WithErrorCode(MaterialConsumptionValidationCodes.FromDateOutOfRange)
            .WithMessage("Start date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must(v => v!.Value >= MinDate && v.Value <= MaxDate)
            .When(x => x.ToDate.HasValue)
            .WithErrorCode(MaterialConsumptionValidationCodes.ToDateOutOfRange)
            .WithMessage("End date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must((query, value) => value!.Value >= query.FromDate!.Value)
            .When(BothDatesInRange)
            .WithErrorCode(MaterialConsumptionValidationCodes.ToDateBeforeFromDate)
            .WithMessage("End date must not be before the start date.");
    }

    private static bool BothDatesInRange(GetMaterialConsumptionQuery query) =>
        query.FromDate is { } from && from >= MinDate && from <= MaxDate &&
        query.ToDate is { } to && to >= MinDate && to <= MaxDate;
}
