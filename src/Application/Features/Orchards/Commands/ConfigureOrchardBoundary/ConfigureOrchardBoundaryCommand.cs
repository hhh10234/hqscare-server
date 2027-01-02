using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;

public sealed record ConfigureOrchardBoundaryCommand(
    Guid OrchardId,
    GeoJsonPolygon Boundary,
    string RowVersion) : ICommand<Result<BoundaryResponse>>, IOrchardBoundaryCommand;
