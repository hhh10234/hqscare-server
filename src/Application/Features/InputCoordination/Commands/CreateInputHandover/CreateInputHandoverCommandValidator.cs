using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputHandover;

internal sealed class CreateInputHandoverCommandValidator : AbstractValidator<CreateInputHandoverCommand>
{
    public CreateInputHandoverCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.ExpectedVersion).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
            body.RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
            body.RuleFor(x => x.TargetOrchardId).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverTargetOrchardIdRequired).WithMessage("The target identifier is required.");
            body.RuleFor(x => x.HandoverCode).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverCodeRequired).WithMessage("HandoverCode is required.");
            body.RuleFor(x => x.HandoverCode).Must(v => v is null || v.Trim().Length <= 50)
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverCodeTooLong).WithMessage("HandoverCode must not exceed 50 characters.");
            body.RuleFor(x => x.HandoverDate).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignHandoverDateRequired).WithMessage("HandoverDate is required.");
            body.RuleFor(x => x.Notes).Must(v => v is null || v.Trim().Length <= 500)
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverNotesTooLong).WithMessage("Notes must not exceed 500 characters.");
            body.RuleFor(x => x.Lines).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesRequired).WithMessage("Lines is required.");
            body.RuleFor(x => x.Lines).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesOutOfRange).WithMessage("Lines must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Lines).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.CampaignItemId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesDuplicate).WithMessage("Lines must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Lines).ChildRules(line =>
            {
                line.RuleFor(x => x.CampaignItemId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverCampaignItemIdRequired).WithMessage("The target identifier is required.");
                line.RuleFor(x => x.HandoverQuantity).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverQuantityRequired).WithMessage("HandoverQuantity is required.");
                line.RuleFor(x => x.HandoverQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverQuantityOutOfRange).WithMessage("HandoverQuantity is outside its supported range or precision.");
            }).WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
