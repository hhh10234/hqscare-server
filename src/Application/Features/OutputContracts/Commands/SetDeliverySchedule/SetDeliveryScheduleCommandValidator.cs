using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.OutputContracts.Commands.SetDeliverySchedule;

public sealed class SetDeliveryScheduleCommandValidator : AbstractValidator<SetDeliveryScheduleCommand>
{
    private const int MaxTranches = 50;

    public SetDeliveryScheduleCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.ContractItemId).NotEmpty().WithErrorCode(OutputContractValidationCodes.ScheduleInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        RuleFor(x => x.Tranches).NotNull().WithErrorCode(OutputContractValidationCodes.ScheduleInvalidValue);
        RuleFor(x => x.Tranches).Must(rows => rows is null || rows.Count <= MaxTranches &&
                rows.All(r => r is { Quantity: > 0m and <= 99_999_999_999_999.9999m, Deadline: not null } && SupplyQuantity.HasValidScale(r.Quantity.Value)))
            .WithMessage("Each tranche needs a positive quantity with at most three decimals and a deadline.")
            .WithErrorCode(OutputContractValidationCodes.ScheduleInvalidValue);
    }
}
