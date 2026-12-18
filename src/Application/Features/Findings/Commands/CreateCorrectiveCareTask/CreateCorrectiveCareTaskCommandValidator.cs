using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Findings.Commands.CreateCorrectiveCareTask;

public sealed class CreateCorrectiveCareTaskCommandValidator : AbstractValidator<CreateCorrectiveCareTaskCommand>
{
    private const decimal MaxDecimal18Scale4 = 99_999_999_999_999.9999m;
    private const int MaxWorkInstructionsLength = 2000;

    public CreateCorrectiveCareTaskCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public CreateCorrectiveCareTaskCommandValidator(TimeProvider timeProvider)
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

        RuleFor(x => x.ExecutionDate)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(CareTaskValidationCodes.ExecutionDateRequired)
            .WithMessage("Execution date is required.")
            .Must(date => date!.Value >= timeProvider.GetVietnamToday())
            .WithErrorCode(CareTaskValidationCodes.ExecutionDatePastDateNotAllowed)
            .WithMessage("Execution date cannot be in the past.");

        RuleFor(x => x.ChosenTreatment)
            .Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t))
            .WithErrorCode(CareTaskValidationCodes.TreatmentRequired)
            .WithMessage("Chosen treatment is required.")
            .Must(t => t!.Trim().Length <= CareTask.MaxChosenTreatmentLength)
            .WithErrorCode(CareTaskValidationCodes.TreatmentTooLong)
            .WithMessage("Chosen treatment cannot exceed 500 characters.");

        RuleFor(x => x.WorkInstructions)
            .Must(w => w is null || w.Trim().Length <= MaxWorkInstructionsLength)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong)
            .WithMessage("Work instructions cannot exceed 2000 characters.");

        RuleFor(x => x.Notes)
            .Must(n => n is null || n.Trim().Length <= CareTask.MaxNotesLength)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong)
            .WithMessage("Notes cannot exceed 1000 characters.");

        RuleFor(x => x.FindingRowVersion)
            .Cascade(CascadeMode.Stop)
            .Must(rv => !string.IsNullOrWhiteSpace(rv))
            .WithErrorCode(CareTaskValidationCodes.FindingRowVersionRequired)
            .WithMessage("Finding row version concurrency token is required.")
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.FindingRowVersionInvalidFormat)
            .WithMessage("Finding row version must be a valid base64 string decoding to 8 bytes.");

        RuleFor(x => x.PlannedResources)
            .Must(HaveNoDuplicateInventoryItems)
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem)
            .WithMessage("Planned resources cannot contain duplicate inventory item identifiers.")
            .When(x => x.PlannedResources is { Count: > 0 });

        When(x => x.PlannedResources is { Count: > 0 }, () =>
        {
            RuleForEach(x => x.PlannedResources)
                .NotNull()
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired)
                .WithMessage("Planned resource element cannot be null.");

            RuleForEach(x => x.PlannedResources)
                .Where(item => item is not null)
                .ChildRules(child =>
                {
                    child.RuleFor(item => item!.InventoryItemId)
                        .Must(id => id.HasValue && id.Value != Guid.Empty)
                        .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired)
                        .WithMessage("Inventory item identifier is required for planned resource.");

                    child.RuleFor(item => item!.PlannedQuantity)
                        .Must(IsValidDecimal18Scale4Positive)
                        .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity)
                        .WithMessage("Planned quantity must be greater than 0, at most 99999999999999.9999, with at most 4 decimal places.");
                })
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);
        });
    }

    private static bool HaveNoDuplicateInventoryItems(IReadOnlyList<CorrectivePlannedResourceInput?>? resources)
    {
        if (resources is null)
        {
            return true;
        }

        var seen = new HashSet<Guid>();
        foreach (var item in resources)
        {
            if (item?.InventoryItemId is { } itemId && itemId != Guid.Empty && !seen.Add(itemId))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidDecimal18Scale4Positive(decimal? value)
    {
        if (!value.HasValue || value.Value <= 0m || value.Value > MaxDecimal18Scale4)
        {
            return false;
        }

        var bits = decimal.GetBits(value.Value);
        var scale = (bits[3] >> 16) & 0x7F;
        return scale <= 4;
    }
}
