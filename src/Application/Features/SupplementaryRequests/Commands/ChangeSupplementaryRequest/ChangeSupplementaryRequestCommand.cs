using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using HQSCare.Application.Features.SupplementaryRequests.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.ChangeSupplementaryRequest;

public sealed record ChangeSupplementaryRequestCommand(Guid OutputContractId, Guid Id, byte[]? ExpectedVersion,
    string Reason, CorrectSupplementaryRequestBody? Correction) : ICommand<Result>, IContractMutationCommand;

internal sealed class ChangeSupplementaryRequestCommandValidator : AbstractValidator<ChangeSupplementaryRequestCommand>
{
    public ChangeSupplementaryRequestCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ExpectedVersion).Must(token => token is { Length: 8 }).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue)
            .Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
            .WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        When(x => x.Correction is not null, () =>
        {
            RuleFor(x => x.Correction!.AdditionalQuantity)
                .Must(q => q > 0 && q <= 99999999999999.9999m && SupplyQuantity.HasValidScale(q))
                .WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
            RuleFor(x => x.Correction!.DeliveryDeadline).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
            RuleFor(x => x.Correction!.ResponseInformation).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue)
                .MaximumLength(500)
                .WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
            RuleFor(x => x.Correction!.Notes).MaximumLength(500).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        });
    }
}
