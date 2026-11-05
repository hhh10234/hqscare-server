using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record PreviewPlantPositionsRequest(
    string Mode,
    int Count);

public sealed record ConfigurePlantPositionsRequest(
    string Mode,
    int Count,
    string LayoutSnapshotToken);

public sealed record CorrectPlantPositionCoordinatesRequest(
    PositionCoordinatesDto Coordinates,
    string RowVersion);
