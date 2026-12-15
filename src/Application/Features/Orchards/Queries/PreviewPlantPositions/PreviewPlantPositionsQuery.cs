using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;

public sealed record PreviewPlantPositionsQuery(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string Mode,
    int Count) : IQuery<Result<PlantPositionPreviewResponse>>;
