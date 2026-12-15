using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

internal sealed class CreateInputCampaignCommandValidator : AbstractValidator<CreateInputCampaignCommand>
{
    public CreateInputCampaignCommandValidator()
    {
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.CampaignName).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameRequired).WithMessage("CampaignName is required.");
            body.RuleFor(x => x.CampaignName).Must(v => v is null || v.Trim().Length <= 200)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameTooLong).WithMessage("CampaignName must not exceed 200 characters.");
            body.RuleFor(x => x.Mode).IsInEnum()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignModeInvalidValue).WithMessage("Campaign mode is invalid.");
            body.RuleFor(x => x.SupplierArrangement).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierArrangementRequired).WithMessage("SupplierArrangement is required.");
            body.RuleFor(x => x.SupplierArrangement).Must(v => v is null || v.Trim().Length <= 250)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierArrangementTooLong).WithMessage("SupplierArrangement must not exceed 250 characters.");
            body.RuleFor(x => x.RegistrationDeadline).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignRegistrationDeadlineRequired).WithMessage("RegistrationDeadline is required.");
            body.RuleFor(x => x.RegistrationStartDate).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.RegistrationStartDateRequired).WithMessage("RegistrationStartDate is required.");
            body.RuleFor(x => x.RegistrationStartDate).Must((input, start) => !start.HasValue || !input.RegistrationDeadline.HasValue || start <= input.RegistrationDeadline)
                .WithErrorCode(InputCoordinationValidationCodes.RegistrationStartDateOutOfRange).WithMessage("RegistrationStartDate must not be after RegistrationDeadline.");
            body.RuleFor(x => x.DeliveryWindowNote).Must(v => v is null || v.Trim().Length <= 500)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignDeliveryWindowNoteTooLong).WithMessage("DeliveryWindowNote must not exceed 500 characters.");
            body.RuleFor(x => x.Notes).Must(v => v is null || v.Trim().Length <= 1000)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignNotesTooLong).WithMessage("Notes must not exceed 1000 characters.");
            body.RuleFor(x => x.Items).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsRequired).WithMessage("Items is required.");
            body.RuleFor(x => x.Items).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsOutOfRange).WithMessage("Items must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Items).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.InputProductId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsDuplicate).WithMessage("Items must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Items).ChildRules(item =>
            {
                item.RuleFor(x => x.InputProductId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignInputProductIdRequired).WithMessage("The target identifier is required.");
                item.RuleFor(x => x.UnitId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitIdRequired).WithMessage("The target identifier is required.");
                item.RuleFor(x => x.EstimatedUnitPrice).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceRequired).WithMessage("EstimatedUnitPrice is required.");
                item.RuleFor(x => x.EstimatedUnitPrice).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 9999999999999999.99m && v.Value % 0.01m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceOutOfRange).WithMessage("EstimatedUnitPrice is outside its supported range or precision.");
                item.RuleFor(x => x.OfferedQuantity).Must(v => !v.HasValue || (v.Value > 0 && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0))
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignOfferedQuantityOutOfRange).WithMessage("Offered quantity must be positive and use at most four decimal places.");
            }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
