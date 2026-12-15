using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.Features.Findings.Commands.AddFindingObservation;

public sealed class AddFindingObservationCommandValidator : AbstractValidator<AddFindingObservationCommand>
{
    public AddFindingObservationCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public AddFindingObservationCommandValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.FindingId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.FindingIdInvalid)
            .WithMessage("Finding identifier cannot be empty.");

        RuleFor(x => x.ObservationDate)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(FindingValidationCodes.ObservationDateRequired)
            .WithMessage("Observation date is required.")
            .Must(date => date!.Value <= timeProvider.GetVietnamToday())
            .WithErrorCode(FindingValidationCodes.ObservationDateFutureDateNotAllowed)
            .WithMessage("Observation date cannot be in the future.");

        RuleFor(x => x.Observation)
            .Cascade(CascadeMode.Stop)
            .Must(text => !string.IsNullOrWhiteSpace(text))
            .WithErrorCode(FindingValidationCodes.ObservationRequired)
            .WithMessage("Observation text is required.")
            .Must(text => text!.Trim().Length <= FindingObservation.MaxObservationLength)
            .WithErrorCode(FindingValidationCodes.ObservationTooLong)
            .WithMessage("Observation text cannot exceed 1000 characters.");

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .Must(rv => !string.IsNullOrWhiteSpace(rv))
            .WithErrorCode(FindingValidationCodes.RowVersionRequired)
            .WithMessage("Row version concurrency token is required.")
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(FindingValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid base64 string decoding to 8 bytes.");
    }
}
