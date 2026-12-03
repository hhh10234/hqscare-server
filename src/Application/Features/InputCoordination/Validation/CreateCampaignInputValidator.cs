using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class CreateCampaignInputValidator : AbstractValidator<CreateCampaignInput>
{
    public CreateCampaignInputValidator()
    {
        RuleFor(x => x.CampaignName).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameRequired).WithMessage("CampaignName is required.");
        RuleFor(x => x.CampaignName).Must(v => v is null || v.Trim().Length <= 200)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameTooLong).WithMessage("CampaignName must not exceed 200 characters.");
        RuleFor(x => x.Mode).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignModeInvalidValue).WithMessage("Campaign mode is invalid.");
        RuleFor(x => x.SupplierArrangement).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierArrangementRequired).WithMessage("SupplierArrangement is required.");
        RuleFor(x => x.SupplierArrangement).Must(v => v is null || v.Trim().Length <= 250)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierArrangementTooLong).WithMessage("SupplierArrangement must not exceed 250 characters.");
        RuleFor(x => x.RegistrationDeadline).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignRegistrationDeadlineRequired).WithMessage("RegistrationDeadline is required.");
        RuleFor(x => x.RegistrationStartDate).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.RegistrationStartDateRequired).WithMessage("RegistrationStartDate is required.");
        RuleFor(x => x.RegistrationStartDate).Must((body, start) => !start.HasValue || !body.RegistrationDeadline.HasValue || start <= body.RegistrationDeadline)
            .WithErrorCode(InputCoordinationValidationCodes.RegistrationStartDateOutOfRange).WithMessage("RegistrationStartDate must not be after RegistrationDeadline.");
        RuleFor(x => x.DeliveryWindowNote).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignDeliveryWindowNoteTooLong).WithMessage("DeliveryWindowNote must not exceed 500 characters.");
        RuleFor(x => x.Notes).Must(v => v is null || v.Trim().Length <= 1000)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignNotesTooLong).WithMessage("Notes must not exceed 1000 characters.");
        RuleFor(x => x.Items).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsRequired).WithMessage("Items is required.");
        RuleFor(x => x.Items).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsOutOfRange).WithMessage("Items must contain between 1 and 100 entries.");
        RuleFor(x => x.Items).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.InputProductId).Distinct().Count() == v.Count)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsDuplicate).WithMessage("Items must not contain null or duplicate entries.");
        RuleForEach(x => x.Items).SetValidator(new CampaignItemInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsInvalidValue);
    }
}
