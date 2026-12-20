using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.Inspections.Common;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.Features.Findings.Commands.CreateFinding;

public sealed class CreateFindingCommandValidator : AbstractValidator<CreateFindingCommand>
{
    public CreateFindingCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public CreateFindingCommandValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.RecordedDate)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(FindingValidationCodes.RecordedDateRequired)
            .WithMessage("Recorded date is required.")
            .Must(date => date!.Value <= timeProvider.GetVietnamToday())
            .WithErrorCode(FindingValidationCodes.RecordedDateFutureDateNotAllowed)
            .WithMessage("Recorded date cannot be in the future.");

        RuleFor(x => x.AffectedScope)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(FindingValidationCodes.ScopeRequired)
            .WithMessage("Affected scope is required.")
            .Must(WireEnumParser.IsExactEnumName<InspectionScope>)
            .WithErrorCode(FindingValidationCodes.ScopeInvalid)
            .WithMessage("Affected scope must be Zone, Row, or Plant.");

        RuleFor(x => x.AffectedScope)
            .Must(HaveSingleMatchingTarget)
            .WithErrorCode(FindingValidationCodes.AffectedScopeInvalidTarget)
            .WithMessage("Exactly one affected target identifier matching the selected scope must be provided.")
            .When(x => WireEnumParser.TryParseExact<InspectionScope>(x.AffectedScope, out _));

        RuleFor(x => x.AffectedZoneId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FindingValidationCodes.AffectedZoneIdInvalid)
            .WithMessage("Affected zone identifier cannot be empty.");

        RuleFor(x => x.AffectedRowId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FindingValidationCodes.AffectedRowIdInvalid)
            .WithMessage("Affected row identifier cannot be empty.");

        RuleFor(x => x.AffectedPlantId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FindingValidationCodes.AffectedPlantIdInvalid)
            .WithMessage("Affected plant identifier cannot be empty.");

        RuleFor(x => x.InspectionResultId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FindingValidationCodes.InspectionResultIdInvalid)
            .WithMessage("Inspection result identifier cannot be empty.");

        RuleFor(x => x.Description)
            .Cascade(CascadeMode.Stop)
            .Must(d => !string.IsNullOrWhiteSpace(d))
            .WithErrorCode(FindingValidationCodes.DescriptionRequired)
            .WithMessage("Finding description is required.")
            .Must(d => d!.Trim().Length <= Finding.MaxDescriptionLength)
            .WithErrorCode(FindingValidationCodes.DescriptionTooLong)
            .WithMessage("Finding description cannot exceed 1000 characters.");

        RuleFor(x => x.Notes)
            .Must(n => n is null || n.Trim().Length <= Finding.MaxNotesLength)
            .WithErrorCode(FindingValidationCodes.NotesTooLong)
            .WithMessage("Finding notes cannot exceed 1000 characters.");
    }

    private static bool HaveSingleMatchingTarget(CreateFindingCommand command, string? scopeRaw)
    {
        if (!WireEnumParser.TryParseExact<InspectionScope>(scopeRaw, out var scope))
        {
            return true;
        }

        var count = (command.AffectedZoneId.HasValue ? 1 : 0)
            + (command.AffectedRowId.HasValue ? 1 : 0)
            + (command.AffectedPlantId.HasValue ? 1 : 0);

        if (count != 1)
        {
            return false;
        }

        return scope switch
        {
            InspectionScope.Zone => command.AffectedZoneId.HasValue,
            InspectionScope.Row => command.AffectedRowId.HasValue,
            InspectionScope.Plant => command.AffectedPlantId.HasValue,
            _ => false
        };
    }
}
