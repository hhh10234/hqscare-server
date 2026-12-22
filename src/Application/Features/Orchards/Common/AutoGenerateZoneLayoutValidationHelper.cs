using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Common;

public interface IAutoGenerateZoneLayoutParameters
{
    Guid OrchardId { get; }
    Guid ZoneId { get; }
    string DirectionMode { get; }
    int? ReferenceEdgeIndex { get; }
    double? BearingDegrees { get; }
    string RowSizingMode { get; }
    int? RowCount { get; }
    double? RowSpacingMeters { get; }
    string PositionSizingMode { get; }
    int? PositionsPerRow { get; }
    double? PlantSpacingMeters { get; }
    double BoundaryMarginMeters { get; }
    string? RowNamePrefix { get; }
    string? ZoneRowVersion { get; }
}

internal static class AutoGenerateZoneLayoutValidationHelper
{
    private const int MaxAutoLayoutRows = 500;
    private const int MaxPositionsPerAutoLayoutRow = 500;
    private const double MaxSpacingMeters = 1000.0;
    private const double MaxBoundaryMarginMeters = 100.0;
    private const int MaxRowNamePrefixLength = 50;

    public static void AddSharedRules<T>(AbstractValidator<T> validator)
        where T : IAutoGenerateZoneLayoutParameters
    {
        validator.RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        validator.RuleFor(x => x.ZoneId)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.");

        validator.RuleFor(x => x.DirectionMode)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.DirectionModeRequired)
            .WithMessage("Direction mode is required.");

        validator.RuleFor(x => x.DirectionMode)
            .Must(m => m is "LongestZoneEdge" or "ZoneEdgeIndex" or "CustomBearing")
            .WithErrorCode(PlantingRowValidationCodes.DirectionModeInvalidValue)
            .WithMessage("Direction mode must be LongestZoneEdge, ZoneEdgeIndex, or CustomBearing.")
            .When(x => !string.IsNullOrEmpty(x.DirectionMode));

        validator.RuleFor(x => x.ReferenceEdgeIndex)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.ReferenceEdgeIndexRequired)
            .WithMessage("Reference edge index is required when DirectionMode is ZoneEdgeIndex.")
            .When(x => string.Equals(x.DirectionMode, "ZoneEdgeIndex", StringComparison.Ordinal));

        validator.RuleFor(x => x.ReferenceEdgeIndex)
            .GreaterThanOrEqualTo(0)
            .WithErrorCode(PlantingRowValidationCodes.ReferenceEdgeIndexOutOfRange)
            .WithMessage("Reference edge index must be zero or positive.")
            .When(x => x.ReferenceEdgeIndex.HasValue);

        validator.RuleFor(x => x.BearingDegrees)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.BearingDegreesRequired)
            .WithMessage("Bearing degrees is required when DirectionMode is CustomBearing.")
            .When(x => string.Equals(x.DirectionMode, "CustomBearing", StringComparison.Ordinal));

        validator.RuleFor(x => x.BearingDegrees)
            .Must(v => !double.IsNaN(v!.Value) && !double.IsInfinity(v!.Value) && v.Value >= 0.0 && v.Value < 360.0)
            .WithErrorCode(PlantingRowValidationCodes.BearingDegreesOutOfRange)
            .WithMessage("Bearing degrees must be in the range [0, 360).")
            .When(x => x.BearingDegrees.HasValue);

        validator.RuleFor(x => x.RowSizingMode)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.RowSizingModeRequired)
            .WithMessage("Row sizing mode is required.");

        validator.RuleFor(x => x.RowSizingMode)
            .Must(m => m is "ByCount" or "BySpacing")
            .WithErrorCode(PlantingRowValidationCodes.RowSizingModeInvalidValue)
            .WithMessage("Row sizing mode must be ByCount or BySpacing.")
            .When(x => !string.IsNullOrEmpty(x.RowSizingMode));

        validator.RuleFor(x => x.RowCount)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.RowCountRequired)
            .WithMessage("Row count is required when RowSizingMode is ByCount.")
            .When(x => string.Equals(x.RowSizingMode, "ByCount", StringComparison.Ordinal));

        validator.RuleFor(x => x.RowCount)
            .InclusiveBetween(1, MaxAutoLayoutRows)
            .WithErrorCode(PlantingRowValidationCodes.RowCountOutOfRange)
            .WithMessage($"Row count must be between 1 and {MaxAutoLayoutRows}.")
            .When(x => x.RowCount.HasValue);

        validator.RuleFor(x => x.RowSpacingMeters)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.RowSpacingMetersRequired)
            .WithMessage("Row spacing in meters is required when RowSizingMode is BySpacing.")
            .When(x => string.Equals(x.RowSizingMode, "BySpacing", StringComparison.Ordinal));

        validator.RuleFor(x => x.RowSpacingMeters)
            .Must(v => !double.IsNaN(v!.Value) && !double.IsInfinity(v!.Value) && v.Value > 0.0 && v.Value <= MaxSpacingMeters)
            .WithErrorCode(PlantingRowValidationCodes.RowSpacingMetersOutOfRange)
            .WithMessage($"Row spacing must be greater than 0 and at most {MaxSpacingMeters} meters.")
            .When(x => x.RowSpacingMeters.HasValue);

        validator.RuleFor(x => x.PositionSizingMode)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.PositionSizingModeRequired)
            .WithMessage("Position sizing mode is required.");

        validator.RuleFor(x => x.PositionSizingMode)
            .Must(m => m is "None" or "ByCountPerRow" or "BySpacing")
            .WithErrorCode(PlantingRowValidationCodes.PositionSizingModeInvalidValue)
            .WithMessage("Position sizing mode must be None, ByCountPerRow, or BySpacing.")
            .When(x => !string.IsNullOrEmpty(x.PositionSizingMode));

        validator.RuleFor(x => x.PositionsPerRow)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.PositionsPerRowRequired)
            .WithMessage("Positions per row is required when PositionSizingMode is ByCountPerRow.")
            .When(x => string.Equals(x.PositionSizingMode, "ByCountPerRow", StringComparison.Ordinal));

        validator.RuleFor(x => x.PositionsPerRow)
            .InclusiveBetween(1, MaxPositionsPerAutoLayoutRow)
            .WithErrorCode(PlantingRowValidationCodes.PositionsPerRowOutOfRange)
            .WithMessage($"Positions per row must be between 1 and {MaxPositionsPerAutoLayoutRow}.")
            .When(x => x.PositionsPerRow.HasValue);

        validator.RuleFor(x => x.PlantSpacingMeters)
            .NotNull()
            .WithErrorCode(PlantingRowValidationCodes.PlantSpacingMetersRequired)
            .WithMessage("Plant spacing in meters is required when PositionSizingMode is BySpacing.")
            .When(x => string.Equals(x.PositionSizingMode, "BySpacing", StringComparison.Ordinal));

        validator.RuleFor(x => x.PlantSpacingMeters)
            .Must(v => !double.IsNaN(v!.Value) && !double.IsInfinity(v!.Value) && v.Value > 0.0 && v.Value <= MaxSpacingMeters)
            .WithErrorCode(PlantingRowValidationCodes.PlantSpacingMetersOutOfRange)
            .WithMessage($"Plant spacing must be greater than 0 and at most {MaxSpacingMeters} meters.")
            .When(x => x.PlantSpacingMeters.HasValue);

        validator.RuleFor(x => x.BoundaryMarginMeters)
            .Must(v => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0.0 && v <= MaxBoundaryMarginMeters)
            .WithErrorCode(PlantingRowValidationCodes.BoundaryMarginMetersOutOfRange)
            .WithMessage($"Boundary margin must be between 0 and {MaxBoundaryMarginMeters} meters.");

        validator.RuleFor(x => x.RowNamePrefix)
            .Must(p => p!.Trim().Length <= MaxRowNamePrefixLength)
            .WithErrorCode(PlantingRowValidationCodes.RowNamePrefixTooLong)
            .WithMessage($"Row name prefix must not exceed {MaxRowNamePrefixLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowNamePrefix));

        validator.RuleFor(x => x.RowNamePrefix)
            .Must(p => p is null || !p.Contains('\uFFFE'))
            .WithErrorCode(PlantingRowValidationCodes.RowNamePrefixInvalidUnicode)
            .WithMessage("Row name prefix must not contain U+FFFE.");
    }
}
