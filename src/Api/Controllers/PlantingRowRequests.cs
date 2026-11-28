using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record CreatePlantingRowRequest(
    string RowCode,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry);

public sealed record CreatePlantingRowByNameRequest(string RowName, GeoJsonLineStringDto RowLineGeometry);

public sealed record UpdatePlantingRowRequest(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion);
