using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

using HQSCare.Application.Features.PhiEvidence.Contracts;

namespace HQSCare.Application.Features.PhiEvidence.Common;

internal static class PhiEvidenceContentRules
{
    internal static bool HasText(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maxLength;

    internal static bool HasRequiredFields(PhiEvidenceInput? input) =>
        input?.Date is { } date
        && date != DateOnly.MinValue
        && (input.EndDate is null || input.EndDate >= date)
        && HasText(input.SourceReference, PhiEvidenceRevision.MaxSourceReferenceLength)
        && HasText(input.SourceContent, PhiEvidenceRevision.MaxSourceContentLength)
        && HasText(input.Reason, PhiEvidenceRevision.MaxReasonLength)
        && ValidOptionalText(input.RegistrationCode, InputProduct.MaxRegistrationCodeLength)
        && ValidOptionalText(input.RegistrationVersion, PhiEvidenceRevision.MaxRegistrationVersionLength)
        && ValidOptionalText(input.ApplicationUse, PhiEvidenceRevision.MaxUseLength)
        && ValidOptionalText(input.ApplicationMethod, PhiEvidenceRevision.MaxMethodLength)
        && ValidOptionalText(input.DoseUnit, PhiEvidenceRevision.MaxDoseUnitLength)
        && ValidDose(input.Dose)
        && ValidDose(input.MinimumDose)
        && ValidDose(input.MaximumDose)
        && (input.PreHarvestIntervalDays is null or >= 0 and <= PhiEvidenceRevision.MaxInterval)
        && (input.ReEntryIntervalHours is null or >= 0 and <= PhiEvidenceRevision.MaxInterval)
        && input.LabelEvidenceRevisionId != Guid.Empty;

    internal static bool MatchesKind(PhiEvidenceDocument evidence, PhiEvidenceInput input, DateOnly seasonStart, DateOnly today)
    {
        if (evidence.DeliveryLotId == Guid.Empty || evidence.InputProductId == Guid.Empty || evidence.TaskResourceId == Guid.Empty)
        {
            return false;
        }

        if (evidence.Kind == PhiEvidenceKind.LabelBasis)
        {
            return evidence is { InputProductId: not null, DeliveryLotId: null, TaskResourceId: null }
                && input is
                {
                    LabelEvidenceRevisionId: null, RegistrationCode: not null, RegistrationVersion: not null,
                    ApplicationUse: not null, ApplicationMethod: not null, Dose: null, DoseUnit: not null,
                    MinimumDose: not null, MaximumDose: not null, PreHarvestIntervalDays: not null
                }
                && input.MinimumDose <= input.MaximumDose
                && ((input.ReEntryApplies == true && input.ReEntryIntervalHours.HasValue)
                    || (input.ReEntryApplies == false && !input.ReEntryIntervalHours.HasValue));
        }

        if (input.RegistrationCode is not null || input.RegistrationVersion is not null || input.MinimumDose.HasValue
            || input.MaximumDose.HasValue || input.PreHarvestIntervalDays.HasValue || input.ReEntryApplies.HasValue
            || input.ReEntryIntervalHours.HasValue)
        {
            return false;
        }

        if (evidence.Kind == PhiEvidenceKind.Application)
        {
            return evidence is { InputProductId: not null, DeliveryLotId: null }
                && input.EndDate is null && input.Date <= today;
        }

        if (input.LabelEvidenceRevisionId.HasValue || input.ApplicationUse is not null || input.ApplicationMethod is not null
            || input.Dose.HasValue || input.DoseUnit is not null)
        {
            return false;
        }

        return evidence.Kind switch
        {
            PhiEvidenceKind.Coverage or PhiEvidenceKind.NonUse =>
                evidence is { DeliveryLotId: null, InputProductId: null, TaskResourceId: null }
                && input.EndDate is not null && input.EndDate <= today,
            PhiEvidenceKind.HarvestSubstitute =>
                evidence is { DeliveryLotId: not null, InputProductId: null, TaskResourceId: null }
                && input.EndDate is null && input.Date >= seasonStart && input.Date <= today,
            PhiEvidenceKind.PlannedHarvest =>
                evidence is { DeliveryLotId: null, InputProductId: null, TaskResourceId: null }
                && input.EndDate is null && input.Date >= seasonStart,
            PhiEvidenceKind.NonPesticideMaterial =>
                evidence is { DeliveryLotId: null, TaskResourceId: not null }
                && input.EndDate is null && input.Date <= today,
            _ => false
        };
    }

    private static bool ValidOptionalText(string? value, int maxLength) => value is null || HasText(value, maxLength);

    private static bool ValidDose(decimal? value) =>
        value is null || value is > 0 and <= PhiEvidenceRevision.MaxDose && decimal.Round(value.Value, 4) == value.Value;
}
