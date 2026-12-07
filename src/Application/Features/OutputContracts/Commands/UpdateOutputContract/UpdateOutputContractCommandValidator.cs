using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;

public sealed class UpdateOutputContractCommandValidator : AbstractValidator<UpdateOutputContractCommand>
{
    public UpdateOutputContractCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("An amendment reason is required.").WithErrorCode(OutputContractValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(OutputContractValidationCodes.ReasonTooLong);
        RuleFor(x => x.BuyerName).NotEmpty().WithErrorCode(OutputContractValidationCodes.BuyerNameRequired);
        RuleFor(x => x.BuyerName).MaximumLength(200).WithErrorCode(OutputContractValidationCodes.BuyerNameTooLong);
        RuleFor(x => x.SigningDate).NotNull().WithErrorCode(OutputContractValidationCodes.SigningDateRequired);
        RuleFor(x => x.ExpiryDate).NotNull().WithErrorCode(OutputContractValidationCodes.ExpiryDateRequired);
        RuleFor(x => x.ExpiryDate).Must((x, expiry) => expiry is null || x.SigningDate is null || expiry >= x.SigningDate)
            .WithMessage("Expiry date must not precede signing date.").WithErrorCode(OutputContractValidationCodes.ExpiryDatePrecedesSigning);
        RuleFor(x => x.Notes).MaximumLength(1000).WithErrorCode(OutputContractValidationCodes.NotesTooLong);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(OutputContractValidationCodes.ItemsRequired);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.Id).Must(id => id is null || id != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.FruitTypeId).Must(id => id.HasValue && id.Value != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            item.RuleFor(x => x.UnitId).Must(id => id.HasValue && id.Value != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            item.RuleFor(x => x.VarietyId).Must(id => id is null || id != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QualityCriteria).NotEmpty().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            item.RuleFor(x => x.QualityCriteria).MaximumLength(1000).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.Grade).MaximumLength(100).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.RequiredQuantity).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            item.RuleFor(x => x.RequiredQuantity).Must(q => q is null || q > 0 && q <= 99_999_999_999_999.9999m && decimal.Round(q.Value, 4) == q)
                .WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.AgreedUnitPrice).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            item.RuleFor(x => x.AgreedUnitPrice).Must(p => p is null || p >= 0 && p <= 9_999_999_999_999_999.99m && decimal.Round(p.Value, 2) == p)
                .WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.DeliveryDeadline).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
            // Existing items may keep a past deadline; a changed one is checked by the handler.
            item.RuleFor(x => x.DeliveryDeadline).Must(d => d is null || d >= clock.GetVietnamToday())
                .When(x => x.Id is null)
                .WithMessage("Delivery deadline must not be in the past.").WithErrorCode(OutputContractValidationCodes.DeliveryDeadlineInPast);
        }).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.Items).Must(items => items is null || items.Where(i => i?.Id is not null).Select(i => i!.Id).Distinct().Count() ==
                items.Count(i => i?.Id is not null))
            .WithMessage("An item identifier must not repeat.").WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.RemovedItemIds).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.RemovedItemIds).Must((x, removed) => removed is null || removed.All(id => id != Guid.Empty) &&
                removed.Distinct().Count() == removed.Count && (x.Items is null || !x.Items.Any(i => i?.Id is { } id && removed.Contains(id))))
            .WithMessage("Removed item identifiers must be distinct and not also be amended.").WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.AppendixUploadId).Must(id => id is null || id != Guid.Empty).WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        RuleFor(x => x.UploadRowVersions).NotNull().WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        RuleFor(x => x.UploadRowVersions).Must((x, versions) => versions is null ||
                (x.AppendixUploadId is { } id
                    ? versions.Count == 1 && versions.TryGetValue(id.ToString("D"), out var token) && IsRowVersion(token)
                    : versions.Count == 0))
            .WithMessage("Upload row versions must match the appendix upload identifier.")
            .WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }

    private static bool IsRowVersion(string? token) => token is not null &&
        Convert.TryFromBase64String(token, new byte[8], out var count) && count == 8;
}
