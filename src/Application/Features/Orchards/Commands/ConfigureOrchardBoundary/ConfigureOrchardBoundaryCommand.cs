using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;

public sealed record ConfigureOrchardBoundaryCommand(
    Guid OrchardId,
    GeoJsonPolygonDto Boundary,
    string RowVersion) : ICommand<Result<BoundaryDto>>, ISpatialCommand;
