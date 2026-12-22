using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewAutoGenerateZoneLayout;

public sealed record PreviewAutoGenerateZoneLayoutQuery(
    Guid OrchardId,
    Guid ZoneId,
    string DirectionMode,
    int? ReferenceEdgeIndex,
    double? BearingDegrees,
    string RowSizingMode,
    int? RowCount,
    double? RowSpacingMeters,
    string PositionSizingMode,
    int? PositionsPerRow,
    double? PlantSpacingMeters,
    double BoundaryMarginMeters,
    string? RowNamePrefix,
    string? ZoneRowVersion) : IQuery<Result<AutoGenerateZoneLayoutPreviewResponse>>, IAutoGenerateZoneLayoutParameters;
