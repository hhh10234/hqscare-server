using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;

public sealed class UpdateCareTaskDetailsCommandValidator : AbstractValidator<UpdateCareTaskDetailsCommand>
{
    public UpdateCareTaskDetailsCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        RuleFor(x => x.ExecutionMethod)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.ExecutionMethodInvalid);

        RuleFor(x => x.WorkInstructions)
            .MaximumLength(2000)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong);

        RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);

        When(x => x.PlannedResources is not null, () =>
        {
            RuleForEach(x => x.PlannedResources)
                .NotNull()
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);

            RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || r.InventoryItemId != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired);

            RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || (r.PlannedQuantity > 0m && r.PlannedQuantity <= 99_999_999_999_999.9999m && (r.PlannedQuantity * 10000m == decimal.Truncate(r.PlannedQuantity * 10000m))))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

            RuleFor(x => x.PlannedResources)
                .Must(list => list == null || list.Where(r => r != null).Select(r => r.InventoryItemId).Distinct().Count() == list.Count(r => r != null))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem);
        });
    }
}
