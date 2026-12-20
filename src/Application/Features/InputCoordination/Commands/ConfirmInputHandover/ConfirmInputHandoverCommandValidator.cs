using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;

internal sealed class ConfirmInputHandoverCommandValidator : AbstractValidator<ConfirmInputHandoverCommand>
{
    public ConfirmInputHandoverCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.ExpectedVersion).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedVersionRequired).WithMessage("The original version is required.");
            body.RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
            body.RuleFor(x => x.Lines).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesRequired).WithMessage("Lines is required.");
            body.RuleFor(x => x.Lines).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesOutOfRange).WithMessage("Lines must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Lines).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.HandoverLineId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesDuplicate).WithMessage("Lines must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Lines).ChildRules(line =>
            {
                line.RuleFor(x => x.HandoverLineId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverLineIdRequired).WithMessage("The target identifier is required.");
                line.RuleFor(x => x.ReceivedQuantity).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverReceivedQuantityRequired).WithMessage("ReceivedQuantity is required.");
                line.RuleFor(x => x.ReceivedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverReceivedQuantityOutOfRange).WithMessage("ReceivedQuantity is outside its supported range or precision.");
                line.RuleFor(x => x.DiscrepancyReason).Must(v => v is null || v.Trim().Length <= 500)
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverDiscrepancyReasonTooLong).WithMessage("DiscrepancyReason must not exceed 500 characters.");
                line.When(x => x.ReceivedQuantity > 0, () =>
                {
                    line.RuleFor(x => x.InventoryItemId).NotEmpty()
                        .WithErrorCode(InputCoordinationValidationCodes.InputHandoverInventoryItemIdRequired).WithMessage("An inventory item is required for a positive receipt.");
                    line.RuleFor(x => x.ExpectedInventoryVersion).NotEmpty()
                        .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionRequired).WithMessage("The original version is required.");
                    line.RuleFor(x => x.ExpectedInventoryVersion).Must(v => v is null || v.Length == 8)
                        .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
                });
            }).WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
