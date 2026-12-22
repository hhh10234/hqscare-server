using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateSupplierDelivery;

internal sealed class CreateSupplierDeliveryCommandValidator : AbstractValidator<CreateSupplierDeliveryCommand>
{
    public CreateSupplierDeliveryCommandValidator()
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
            body.RuleFor(x => x.DeliveryReference).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceRequired).WithMessage("DeliveryReference is required.");
            body.RuleFor(x => x.DeliveryReference).Must(v => v is null || v.Trim().Length <= 100)
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceTooLong).WithMessage("DeliveryReference must not exceed 100 characters.");
            body.RuleFor(x => x.DeliveryDate).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignDeliveryDateRequired).WithMessage("DeliveryDate is required.");
            body.RuleFor(x => x.Note).Must(v => v is null || v.Trim().Length <= 1000)
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryNoteTooLong).WithMessage("Note must not exceed 1000 characters.");
            body.RuleFor(x => x.Lines).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesRequired).WithMessage("Lines is required.");
            body.RuleFor(x => x.Lines).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesOutOfRange).WithMessage("Lines must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Lines).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.CampaignItemId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesDuplicate).WithMessage("Lines must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Lines).ChildRules(line =>
            {
                line.RuleFor(x => x.CampaignItemId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryCampaignItemIdRequired).WithMessage("The target identifier is required.");
                line.RuleFor(x => x.ReceivedQuantity).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityRequired).WithMessage("ReceivedQuantity is required.");
                line.RuleFor(x => x.ReceivedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityOutOfRange).WithMessage("ReceivedQuantity is outside its supported range or precision.");
                line.RuleFor(x => x.Note).Must(v => v is null || v.Trim().Length <= 500)
                    .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryNoteTooLong).WithMessage("Note must not exceed 500 characters.");
            }).WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryLinesInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
