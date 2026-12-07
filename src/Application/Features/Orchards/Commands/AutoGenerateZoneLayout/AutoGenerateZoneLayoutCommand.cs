using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.AutoGenerateZoneLayout;

public sealed record AutoGenerateZoneLayoutCommand(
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
    string? ZoneRowVersion) : ICommand<Result<AutoGenerateZoneLayoutResponse>>, ISpatialCommand, IAutoGenerateZoneLayoutParameters;
