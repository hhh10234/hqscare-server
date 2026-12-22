using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestRecords.Validation;

internal static class HarvestRecordRules
{
    internal static void AddQuantityRules<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, Guid?>> measurementUnitId,
        Expression<Func<T, decimal?>> enteredQuantity,
        Expression<Func<T, IReadOnlyList<HarvestGradeQuantityInput?>?>> gradeQuantities)
    {
        var getGradeQuantities = gradeQuantities.Compile();
        // Keep the original member expression so FluentValidation retains indexed property paths.
        var gradeLines = Expression.Lambda<Func<T, IEnumerable<HarvestGradeQuantityInput?>>>(
            gradeQuantities.Body, gradeQuantities.Parameters);

        validator.RuleFor(measurementUnitId)
            .Must(id => id.HasValue && id.Value != Guid.Empty)
            .WithErrorCode(HarvestRecordValidationCodes.MeasurementUnitIdRequired)
            .WithMessage("Measurement unit identifier is required.");

        validator.RuleFor(enteredQuantity)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.EnteredQuantityRequired)
            .WithMessage("Entered quantity is required.");

        validator.RuleFor(gradeQuantities)
            .Must(l => l is null || l.Count <= HarvestGrade.MaxGradesPerVariety)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesTooMany)
            .WithMessage($"No more than {HarvestGrade.MaxGradesPerVariety} grade lines are allowed.");

        validator.RuleForEach(gradeLines)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired)
            .WithMessage("Harvest grade identifier is required.");

        validator.RuleForEach(gradeLines)
            .Must((command, line) => line?.HarvestGradeId is not { } id || id == Guid.Empty || getGradeQuantities(command)!.Count(other => other?.HarvestGradeId == id) == 1)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate)
            .WithMessage("Each harvest grade can appear in only one grade line.");

        validator.RuleForEach(gradeLines)
            .Where(line => line is not null)
            .ChildRules(line =>
            {
                line.RuleFor(l => l!.HarvestGradeId)
                    .Must(id => id.HasValue && id.Value != Guid.Empty)
                    .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired)
                    .WithMessage("Harvest grade identifier is required.");

                line.RuleFor(l => l!.QuantityKg)
                    .NotNull()
                    .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired)
                    .WithMessage("Grade quantity in kilograms is required.");
            })
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired);
    }
}
