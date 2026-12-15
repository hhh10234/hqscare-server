using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Validation;

public static class PlantingRowValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "PlantingRow.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Zone identifier is required.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Field-level validation error for zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "PlantingRow.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Planting row identifier is required.",
        Conditions = "The planting row ID is Guid.Empty.",
        Distinctions = "Field-level validation error for planting row identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowIdRequired = "PlantingRow.RowId.Required";

    [ValidationCodeMetadata(
        Description = "Row code is required.",
        Conditions = "Row code field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for planting row code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCodeRequired = "PlantingRow.RowCode.Required";

    [ValidationCodeMetadata(
        Description = "Row code must not exceed 50 characters.",
        Conditions = "Row code length exceeds 50 characters.",
        Distinctions = "Field-level validation error for maximum planting row code length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCodeTooLong = "PlantingRow.RowCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Row name is required.",
        Conditions = "Row name field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for planting row name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNameRequired = "PlantingRow.RowName.Required";

    [ValidationCodeMetadata(
        Description = "Row name must not exceed 100 characters.",
        Conditions = "Row name length exceeds 100 characters.",
        Distinctions = "Field-level validation error for maximum planting row name length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNameTooLong = "PlantingRow.RowName.TooLong";

    [ValidationCodeMetadata(
        Description = "Row name contains a disallowed Unicode character.",
        Conditions = "The bound row name contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.")]
    public const string RowNameInvalidUnicode = "PlantingRow.RowName.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Planting row line geometry is required.",
        Conditions = "Planting row line geometry payload is null or omitted.",
        Distinctions = "Field-level validation error for planting row line geometry.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowLineGeometryRequired = "PlantingRow.RowLineGeometry.Required";

    [ValidationCodeMetadata(
        Description = "Planting row line geometry format is invalid.",
        Conditions = "Planting row line geometry does not match RFC 7946 GeoJSON LineString format or coordinate ranges.",
        Distinctions = "Field-level validation error for planting row line geometry format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowLineGeometryInvalidFormat = "PlantingRow.RowLineGeometry.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "PlantingRow.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "PlantingRow.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Direction mode is required.",
        Conditions = "DirectionMode field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for zone auto-layout direction mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DirectionModeRequired = "PlantingRow.DirectionMode.Required";

    [ValidationCodeMetadata(
        Description = "Direction mode is invalid.",
        Conditions = "DirectionMode is not one of LongestZoneEdge, ZoneEdgeIndex, or CustomBearing.",
        Distinctions = "Field-level validation error for unsupported auto-layout direction mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DirectionModeInvalidValue = "PlantingRow.DirectionMode.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Reference edge index is required when DirectionMode is ZoneEdgeIndex.",
        Conditions = "DirectionMode is ZoneEdgeIndex and ReferenceEdgeIndex is null.",
        Distinctions = "Conditional field-level validation error for zone edge index selection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReferenceEdgeIndexRequired = "PlantingRow.ReferenceEdgeIndex.Required";

    [ValidationCodeMetadata(
        Description = "Reference edge index is out of range.",
        Conditions = "ReferenceEdgeIndex is negative.",
        Distinctions = "Field-level validation error for zone polygon edge index bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReferenceEdgeIndexOutOfRange = "PlantingRow.ReferenceEdgeIndex.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Bearing degrees is required when DirectionMode is CustomBearing.",
        Conditions = "DirectionMode is CustomBearing and BearingDegrees is null.",
        Distinctions = "Conditional field-level validation error for custom bearing angle.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BearingDegreesRequired = "PlantingRow.BearingDegrees.Required";

    [ValidationCodeMetadata(
        Description = "Bearing degrees is out of range.",
        Conditions = "BearingDegrees is NaN, infinity, less than 0, or greater than or equal to 360.",
        Distinctions = "Field-level validation error for bearing angle range [0, 360).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BearingDegreesOutOfRange = "PlantingRow.BearingDegrees.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Row sizing mode is required.",
        Conditions = "RowSizingMode field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for zone auto-layout row sizing mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowSizingModeRequired = "PlantingRow.RowSizingMode.Required";

    [ValidationCodeMetadata(
        Description = "Row sizing mode is invalid.",
        Conditions = "RowSizingMode is not one of ByCount or BySpacing.",
        Distinctions = "Field-level validation error for unsupported auto-layout row sizing mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowSizingModeInvalidValue = "PlantingRow.RowSizingMode.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Row count is required when RowSizingMode is ByCount.",
        Conditions = "RowSizingMode is ByCount and RowCount is null.",
        Distinctions = "Conditional field-level validation error for target row count.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCountRequired = "PlantingRow.RowCount.Required";

    [ValidationCodeMetadata(
        Description = "Row count is out of range.",
        Conditions = "RowCount is less than 1 or exceeds the maximum supported row count.",
        Distinctions = "Field-level validation error for auto-layout row count bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCountOutOfRange = "PlantingRow.RowCount.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Row spacing in meters is required when RowSizingMode is BySpacing.",
        Conditions = "RowSizingMode is BySpacing and RowSpacingMeters is null.",
        Distinctions = "Conditional field-level validation error for row spacing.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowSpacingMetersRequired = "PlantingRow.RowSpacingMeters.Required";

    [ValidationCodeMetadata(
        Description = "Row spacing in meters is out of range.",
        Conditions = "RowSpacingMeters is NaN, infinity, less than or equal to 0, or exceeds the maximum allowed spacing.",
        Distinctions = "Field-level validation error for auto-layout row spacing bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowSpacingMetersOutOfRange = "PlantingRow.RowSpacingMeters.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Position sizing mode is required.",
        Conditions = "PositionSizingMode field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for zone auto-layout position sizing mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionSizingModeRequired = "PlantingRow.PositionSizingMode.Required";

    [ValidationCodeMetadata(
        Description = "Position sizing mode is invalid.",
        Conditions = "PositionSizingMode is not one of None, ByCountPerRow, or BySpacing.",
        Distinctions = "Field-level validation error for unsupported auto-layout position sizing mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionSizingModeInvalidValue = "PlantingRow.PositionSizingMode.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Positions per row is required when PositionSizingMode is ByCountPerRow.",
        Conditions = "PositionSizingMode is ByCountPerRow and PositionsPerRow is null.",
        Distinctions = "Conditional field-level validation error for positions per row count.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionsPerRowRequired = "PlantingRow.PositionsPerRow.Required";

    [ValidationCodeMetadata(
        Description = "Positions per row is out of range.",
        Conditions = "PositionsPerRow is less than 1 or exceeds the maximum supported positions per row.",
        Distinctions = "Field-level validation error for auto-layout positions per row bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionsPerRowOutOfRange = "PlantingRow.PositionsPerRow.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Plant spacing in meters is required when PositionSizingMode is BySpacing.",
        Conditions = "PositionSizingMode is BySpacing and PlantSpacingMeters is null.",
        Distinctions = "Conditional field-level validation error for plant spacing.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantSpacingMetersRequired = "PlantingRow.PlantSpacingMeters.Required";

    [ValidationCodeMetadata(
        Description = "Plant spacing in meters is out of range.",
        Conditions = "PlantSpacingMeters is NaN, infinity, less than or equal to 0, or exceeds the maximum allowed spacing.",
        Distinctions = "Field-level validation error for auto-layout plant spacing bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantSpacingMetersOutOfRange = "PlantingRow.PlantSpacingMeters.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Boundary margin in meters is out of range.",
        Conditions = "BoundaryMarginMeters is NaN, infinity, negative, or exceeds the maximum allowed margin.",
        Distinctions = "Field-level validation error for zone boundary margin bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryMarginMetersOutOfRange = "PlantingRow.BoundaryMarginMeters.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Row name prefix must not exceed 50 characters.",
        Conditions = "Trimmed RowNamePrefix length exceeds 50 characters.",
        Distinctions = "Field-level validation error for optional auto-layout row name prefix length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNamePrefixTooLong = "PlantingRow.RowNamePrefix.TooLong";

    [ValidationCodeMetadata(
        Description = "Row name prefix contains a disallowed Unicode character.",
        Conditions = "The bound RowNamePrefix contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNamePrefixInvalidUnicode = "PlantingRow.RowNamePrefix.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Zone row version token is required.",
        Conditions = "ZoneRowVersion field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for target zone optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneRowVersionRequired = "PlantingRow.ZoneRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Zone row version token format is invalid.",
        Conditions = "ZoneRowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for target zone optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneRowVersionInvalidFormat = "PlantingRow.ZoneRowVersion.InvalidFormat";
}
