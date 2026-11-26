using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;

public sealed class VerifyCareTaskCommandValidator : AbstractValidator<VerifyCareTaskCommand>
{
    public VerifyCareTaskCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public VerifyCareTaskCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);

        RuleFor(x => x.ResourceVerifications)
            .Must(BeValidResourceVerifications)
            .When(x => x.ResourceVerifications is not null)
            .WithErrorCode(CareTaskValidationCodes.ResourceVerificationsItemInvalid);

        RuleFor(x => x.TotalLaborCost)
            .Must(cost => !cost.HasValue || (cost.Value >= 0m && cost.Value <= 9999999999999999.99m && cost.Value == decimal.Round(cost.Value, 2, MidpointRounding.ToEven)))
            .When(x => x.TotalLaborCost.HasValue)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostInvalid);

        RuleFor(x => x.ActualVerifiedDate)
            .Must(date =>
            {
                if (!date.HasValue)
                {
                    return true;
                }

                var todayInVietnam = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
                return date.Value <= todayInVietnam;
            })
            .When(x => x.ActualVerifiedDate.HasValue)
            .WithErrorCode(CareTaskValidationCodes.ActualVerifiedDateFutureDate);
    }

    private const decimal MaxQuantity = 99999999999999.9999m;

    private static bool BeValidResourceVerifications(IReadOnlyList<ResourceVerificationItemDto>? items)
    {
        if (items is null)
        {
            return true;
        }

        foreach (var item in items)
        {
            if (item is null)
            {
                return false;
            }

            if (item.InventoryItemId == Guid.Empty)
            {
                return false;
            }

            if (item.ActualQuantityUsed.HasValue)
            {
                if (item.ActualQuantityUsed.Value < 0m || item.ActualQuantityUsed.Value > MaxQuantity)
                {
                    return false;
                }

                if (item.ActualQuantityUsed.Value != decimal.Round(item.ActualQuantityUsed.Value, 4, MidpointRounding.ToEven))
                {
                    return false;
                }
            }

            if (item.ReturnedQuantity.HasValue)
            {
                if (item.ReturnedQuantity.Value < 0m || item.ReturnedQuantity.Value > MaxQuantity || item.ReturnedQuantity.Value % 1m != 0m)
                {
                    return false;
                }
            }

            if (item.DamagedQuantity.HasValue)
            {
                if (item.DamagedQuantity.Value < 0m || item.DamagedQuantity.Value > MaxQuantity || item.DamagedQuantity.Value % 1m != 0m)
                {
                    return false;
                }
            }

            if (item.LostQuantity.HasValue)
            {
                if (item.LostQuantity.Value < 0m || item.LostQuantity.Value > MaxQuantity || item.LostQuantity.Value % 1m != 0m)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
