using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;

public sealed class CreateOutputContractCommandValidator : AbstractValidator<CreateOutputContractCommand>
{
    public CreateOutputContractCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.ContractCode).NotEmpty().WithErrorCode(OutputContractValidationCodes.ContractCodeRequired);
        RuleFor(x => x.ContractCode).MaximumLength(50).WithErrorCode(OutputContractValidationCodes.ContractCodeTooLong);
        RuleFor(x => x.BuyerName).NotEmpty().WithErrorCode(OutputContractValidationCodes.BuyerNameRequired);
        RuleFor(x => x.BuyerName).MaximumLength(200).WithErrorCode(OutputContractValidationCodes.BuyerNameTooLong);
        RuleFor(x => x.SigningDate).NotNull().WithErrorCode(OutputContractValidationCodes.SigningDateRequired);
        RuleFor(x => x.SigningDate).Must(date => date is null || date <= clock.GetVietnamToday())
            .WithMessage("Signing date must not be after today in Vietnam.").WithErrorCode(OutputContractValidationCodes.SigningDateInFuture);
        RuleFor(x => x.ExpiryDate).NotNull().WithErrorCode(OutputContractValidationCodes.ExpiryDateRequired);
        RuleFor(x => x.ExpiryDate).Must((x, expiry) => expiry is null || x.SigningDate is null || expiry >= x.SigningDate)
            .WithMessage("Expiry date must not precede signing date.").WithErrorCode(OutputContractValidationCodes.ExpiryDatePrecedesSigning);
        RuleFor(x => x.Notes).MaximumLength(1000).WithErrorCode(OutputContractValidationCodes.NotesTooLong);
        RuleFor(x => x.PenaltyTerms).MaximumLength(OutputContract.MaxPenaltyTermsLength).WithErrorCode(OutputContractValidationCodes.PenaltyTermsTooLong);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(OutputContractValidationCodes.ItemsRequired);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            OutputContractItemRules.Register(item,
                x => x.FruitTypeId, x => x.UnitId, x => x.VarietyId,
                x => x.QualityCriteria, x => x.Grade, x => x.RequiredQuantity,
                x => x.AgreedUnitPrice, x => x.DeliveryDeadline, x => x.TolerancePercent);
            item.RuleFor(x => x.DeliveryDeadline).Must(d => d is null || d >= clock.GetVietnamToday())
                .WithMessage("Delivery deadline must not be in the past.").WithErrorCode(OutputContractValidationCodes.DeliveryDeadlineInPast);
        }).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.CommercialUploadIds).NotNull().WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        RuleFor(x => x.UploadRowVersions).NotNull().WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        RuleFor(x => x.UploadRowVersions).Must((x, versions) =>
            x.CommercialUploadIds is not null && versions is not null &&
            x.CommercialUploadIds.All(id => id != Guid.Empty) &&
            x.CommercialUploadIds.Distinct().Count() == x.CommercialUploadIds.Count &&
            versions.Count == x.CommercialUploadIds.Count &&
            x.CommercialUploadIds.All(id => versions.TryGetValue(id.ToString("D"), out var token) && IsRowVersion(token)))
            .WithMessage("Upload row versions must match distinct upload identifiers.")
            .WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }

    private static bool IsRowVersion(string? token) => token is not null &&
        Convert.TryFromBase64String(token, new byte[8], out var count) && count == 8;
}
