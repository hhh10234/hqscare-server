using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.Inspections.Common;
using HQSCare.Application.Features.Inspections.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.Inspections.Commands.CreateInspection;

public sealed class CreateInspectionCommandValidator : AbstractValidator<CreateInspectionCommand>
{
    public CreateInspectionCommandValidator()
    {
        When(x => x.ExistingInspectionId.HasValue, () =>
        {
            RuleFor(x => x.ExistingInspectionId).NotEqual(Guid.Empty)
                .WithErrorCode(CommonValidationCodes.InspectionIdInvalid);
            RuleFor(x => x.Reason).Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
                .WithErrorCode(InspectionValidationCodes.CorrectionReasonInvalid);
            RuleFor(x => x.RowVersion).Must(RowVersionHelper.IsValidRowVersion)
                .WithErrorCode(InspectionValidationCodes.CorrectionRowVersionInvalid);
        });
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.InspectionDate)
            .NotNull()
            .WithErrorCode(InspectionValidationCodes.DateRequired)
            .WithMessage("Inspection date is required.");

        RuleFor(x => x.Scope)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(InspectionValidationCodes.ScopeRequired)
            .WithMessage("Inspection scope is required.")
            .Must(WireEnumParser.IsExactEnumName<InspectionScope>)
            .WithErrorCode(InspectionValidationCodes.ScopeInvalid)
            .WithMessage("Inspection scope must be Zone, Row, or Plant.");

        RuleFor(x => x.Result)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(InspectionValidationCodes.ResultRequired)
            .WithMessage("Inspection result is required.")
            .Must(WireEnumParser.IsExactEnumName<InspectionOutcome>)
            .WithErrorCode(InspectionValidationCodes.ResultInvalid)
            .WithMessage("Inspection result must be NoAbnormality or AbnormalityFound.");

        RuleFor(x => x.Scope)
            .Must(HaveSingleMatchingTarget)
            .WithErrorCode(InspectionValidationCodes.TargetScopeInvalidTarget)
            .WithMessage("Exactly one target identifier matching the selected scope must be provided.")
            .When(x => WireEnumParser.TryParseExact<InspectionScope>(x.Scope, out _));

        RuleFor(x => x.TargetZoneId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(InspectionValidationCodes.TargetZoneIdInvalid)
            .WithMessage("Target zone identifier cannot be empty.");

        RuleFor(x => x.TargetRowId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(InspectionValidationCodes.TargetRowIdInvalid)
            .WithMessage("Target row identifier cannot be empty.");

        RuleFor(x => x.TargetPlantId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(InspectionValidationCodes.TargetPlantIdInvalid)
            .WithMessage("Target plant identifier cannot be empty.");

        RuleFor(x => x.PlannedCareActionId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(InspectionValidationCodes.PlannedCareActionIdInvalid)
            .WithMessage("Planned care action identifier cannot be empty.");

        RuleFor(x => x.Notes)
            .Must(notes => notes is null || notes.Trim().Length <= InspectionResult.MaxNotesLength)
            .WithErrorCode(InspectionValidationCodes.NotesTooLong)
            .WithMessage("Inspection notes cannot exceed 1000 characters.");
    }

    private static bool HaveSingleMatchingTarget(CreateInspectionCommand command, string? scopeRaw)
    {
        if (!WireEnumParser.TryParseExact<InspectionScope>(scopeRaw, out var scope))
        {
            return true;
        }

        var count = (command.TargetZoneId.HasValue ? 1 : 0)
            + (command.TargetRowId.HasValue ? 1 : 0)
            + (command.TargetPlantId.HasValue ? 1 : 0);

        if (count != 1)
        {
            return false;
        }

        return scope switch
        {
            InspectionScope.Zone => command.TargetZoneId.HasValue,
            InspectionScope.Row => command.TargetRowId.HasValue,
            InspectionScope.Plant => command.TargetPlantId.HasValue,
            _ => false
        };
    }
}
