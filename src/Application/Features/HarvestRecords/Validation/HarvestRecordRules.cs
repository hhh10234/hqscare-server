using System.Linq.Expressions;
using FluentValidation;

namespace HQSCare.Application.Features.HarvestRecords.Validation;

internal static class HarvestRecordRules
{
    internal static void AddQuantityRules<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, Guid?>> measurementUnitId,
        Expression<Func<T, decimal?>> enteredQuantity)
    {
        validator.RuleFor(measurementUnitId)
            .Must(id => id.HasValue && id.Value != Guid.Empty)
            .WithErrorCode(HarvestRecordValidationCodes.MeasurementUnitIdRequired)
            .WithMessage("Measurement unit identifier is required.");

        validator.RuleFor(enteredQuantity)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.EnteredQuantityRequired)
            .WithMessage("Entered quantity is required.");
    }
}
