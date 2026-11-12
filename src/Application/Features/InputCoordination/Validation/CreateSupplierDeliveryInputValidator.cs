using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class CreateSupplierDeliveryInputValidator : AbstractValidator<CreateSupplierDeliveryInput>
{
    public CreateSupplierDeliveryInputValidator()
    {
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        RuleFor(x => x.DeliveryReference).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceRequired).WithMessage("DeliveryReference is required.");
        RuleFor(x => x.DeliveryReference).Must(v => v is null || v.Trim().Length <= 100)
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceTooLong).WithMessage("DeliveryReference must not exceed 100 characters.");
        RuleFor(x => x.DeliveryDate).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignDeliveryDateRequired).WithMessage("DeliveryDate is required.");
        RuleFor(x => x.Note).Must(v => v is null || v.Trim().Length <= 1000)
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryNoteTooLong).WithMessage("Note must not exceed 1000 characters.");
        RuleFor(x => x.Lines).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesRequired).WithMessage("Lines is required.");
        RuleFor(x => x.Lines).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesOutOfRange).WithMessage("Lines must contain between 1 and 100 entries.");
        RuleFor(x => x.Lines).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.CampaignItemId).Distinct().Count() == v.Count)
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesDuplicate).WithMessage("Lines must not contain null or duplicate entries.");
        RuleForEach(x => x.Lines).SetValidator(new SupplierLineInputValidator()).WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesInvalidValue);
    }
}
