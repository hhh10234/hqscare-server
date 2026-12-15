using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;

public sealed class CloseShortOutputContractCommandValidator : AbstractValidator<CloseShortOutputContractCommand>
{
    private const decimal MaxQuantity = 99_999_999_999_999.9999m;

    public CloseShortOutputContractCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("A closure reason is required.").WithErrorCode(OutputContractValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(OutputContractValidationCodes.ReasonTooLong);
        RuleFor(x => x.HandoverDate).NotNull().WithErrorCode(OutputContractValidationCodes.HandoverDateRequired);
        RuleFor(x => x.HandoverDate).Must(date => date is null || date <= clock.GetVietnamToday())
            .WithMessage("Handover date must not be after today in Vietnam.").WithErrorCode(OutputContractValidationCodes.HandoverDateInFuture);
        RuleFor(x => x.BuyerDeliveries).NotEmpty().WithErrorCode(OutputContractValidationCodes.BuyerDeliveriesRequired);
        RuleFor(x => x.BuyerDeliveries).Must(lines => lines is null || lines.Count == 0 || ValidLines(lines))
            .WithMessage("Each buyer delivery line needs a distinct contract item and a non-negative quantity with at most four decimals.")
            .WithErrorCode(OutputContractValidationCodes.BuyerDeliveriesInvalidValue);
        // Final documents are optional when closing short; when present they follow the completion rules.
        RuleFor(x => x.FinalUploadIds).NotNull().WithErrorCode(OutputContractValidationCodes.FinalUploadIdsInvalidValue);
        RuleFor(x => x.FinalUploadIds).Must(ids => ids is null || ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithMessage("Final upload identifiers must be distinct and non-empty.").WithErrorCode(OutputContractValidationCodes.FinalUploadIdsInvalidValue);
        RuleFor(x => x.PrimaryFinalUploadId).Must((x, primary) => x.FinalUploadIds is { Count: > 0 }
                ? primary.HasValue && x.FinalUploadIds.Contains(primary.Value)
                : primary is null)
            .WithMessage("The primary final upload must be one of the final uploads, and absent without uploads.")
            .WithErrorCode(OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads);
        RuleFor(x => x.UploadRowVersions).NotNull().WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        RuleFor(x => x.UploadRowVersions).Must((x, versions) =>
            x.FinalUploadIds is null || versions is not null && versions.Count == x.FinalUploadIds.Distinct().Count() &&
            x.FinalUploadIds.All(id => versions.TryGetValue(id.ToString("D"), out var token) && IsRowVersion(token)))
            .WithMessage("Upload row versions must match distinct upload identifiers.")
            .WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }

    private static bool ValidLines(IReadOnlyList<BuyerDeliveryInput> lines) =>
        lines.All(line => line is not null && line.ContractItemId != Guid.Empty && line.Quantity is { } q &&
            q >= 0 && q <= MaxQuantity && decimal.Round(q, 4) == q) &&
        lines.Select(line => line.ContractItemId).Distinct().Count() == lines.Count;

    private static bool IsRowVersion(string? token) => token is not null &&
        Convert.TryFromBase64String(token, new byte[8], out var count) && count == 8;
}
