using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;
using HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;
using HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.DeleteZone;
using HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;
using HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.UpdateZone;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetAllZones;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using HQSCare.Application.Features.Orchards.Queries.GetZoneById;
using HQSCare.Application.Features.Orchards.Queries.GetZoneNameOptions;
using HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class OrchardsController : ApiControllerBase
{
    [HttpGet("{orchardId:guid}/boundary", Name = "Orchards_GetBoundary")]
    [ProducesResponseType(typeof(BoundaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBoundaryAsync(
        [FromRoute] Guid orchardId,
        CancellationToken ct)
    {
        var result = await Sender.Send(new GetOrchardBoundaryQuery(orchardId), ct);
        return HandleResult(result);
    }

    [HttpPost("{orchardId:guid}/boundary", Name = "Orchards_ConfigureBoundary")]
    [ProducesResponseType(typeof(BoundaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfigureBoundaryAsync(
        [FromRoute] Guid orchardId,
        [FromBody] ConfigureBoundaryRequest request,
        CancellationToken ct)
    {
        var command = new ConfigureOrchardBoundaryCommand(orchardId, request.Boundary, request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/zones", Name = "Orchards_GetZones")]
    [ProducesResponseType(typeof(PaginatedList<ZoneResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZonesAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var query = new GetZonesPagedQuery(orchardId, pageNumber, pageSize);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/zones/name-options", Name = "Orchards_GetZoneNameOptions")]
    [ProducesResponseType(typeof(PaginatedList<ZoneNameOptionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZoneNameOptionsAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] string? searchTerm = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await Sender.Send(new GetZoneNameOptionsQuery(orchardId, searchTerm, pageNumber, pageSize), ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/zones/all", Name = "Orchards_GetAllZones")]
    [ProducesResponseType(typeof(ZoneMapListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetAllZonesAsync(
        [FromRoute] Guid orchardId,
        CancellationToken ct = default)
    {
        var query = new GetAllZonesQuery(orchardId);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/spatial-summary", Name = "Orchards_GetSpatialSummary")]
    [ProducesResponseType(typeof(OrchardSpatialSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSpatialSummaryAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] Guid? varietyId = null,
        [FromQuery] bool includeRowBreakdown = false,
        [FromQuery] Guid? fruitTypeId = null,
        CancellationToken ct = default)
    {
        var query = new GetOrchardSpatialSummaryQuery(
            orchardId,
            zoneId,
            varietyId,
            includeRowBreakdown,
            fruitTypeId,
            HasObsoleteFruitTypeQuery: Request.Query.ContainsKey("fruitType"));
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/zones/{zoneId:guid}", Name = "Orchards_GetZone")]
    [ProducesResponseType(typeof(ZoneResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZoneAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        CancellationToken ct)
    {
        var query = new GetZoneByIdQuery(orchardId, zoneId);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPost("{orchardId:guid}/zones", Name = "Orchards_CreateZone")]
    [ProducesResponseType(typeof(ZoneResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateZoneAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateZoneRequest request,
        CancellationToken ct)
    {
        var command = new CreateZoneCommand(orchardId, request.ZoneName, request.ZonePolygon);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/zones/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{orchardId:guid}/zones/{zoneId:guid}", Name = "Orchards_UpdateZone")]
    [ProducesResponseType(typeof(ZoneResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateZoneAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromBody] UpdateZoneRequest request,
        CancellationToken ct)
    {
        var command = new UpdateZoneCommand(orchardId, zoneId, request.ZoneName, request.ZonePolygon, request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpDelete("{orchardId:guid}/zones/{zoneId:guid}", Name = "Orchards_DeleteZone")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteZoneAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromQuery] string rowVersion,
        CancellationToken ct)
    {
        var command = new DeleteZoneCommand(orchardId, zoneId, rowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId}/care-schedule", Name = "Orchards_GetCareSchedule")]
    [ProducesResponseType(typeof(CareScheduleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCareScheduleAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] Guid? cropSeasonId = null,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] Guid? stageId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] string? careType = null,
        [FromQuery] string? status = null,
        [FromQuery] string? operationalState = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: orchardId,
            CropSeasonId: cropSeasonId,
            ZoneId: zoneId,
            StageId: stageId,
            FromDate: fromDate,
            ToDate: toDate,
            CareType: careType,
            Status: status,
            OperationalState: operationalState,
            PageNumber: pageNumber,
            PageSize: pageSize);

        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPost("{orchardId:guid}/relocate", Name = "Orchards_RelocateOrchard")]
    [ProducesResponseType(typeof(RelocateOrchardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RelocateOrchardAsync(
        [FromRoute] Guid orchardId,
        [FromBody] RelocateOrchardRequest request,
        CancellationToken ct)
    {
        var command = new RelocateOrchardCommand(orchardId, request.TargetCenter, request.BoundaryRowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{orchardId:guid}/versions", Name = "Orchards_CreateLayoutVersion")]
    [ProducesResponseType(typeof(OrchardLayoutVersionSummaryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateLayoutVersionAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateOrchardLayoutVersionRequest request,
        CancellationToken ct)
    {
        var command = new CreateOrchardLayoutVersionCommand(
            orchardId,
            request.VersionName,
            request.Notes,
            request.CropSeasonId);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/versions/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("{orchardId:guid}/versions", Name = "Orchards_GetLayoutVersions")]
    [ProducesResponseType(typeof(PaginatedList<OrchardLayoutVersionSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLayoutVersionsAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] Guid? cropSeasonId = null,
        [FromQuery] string? sourceType = null,
        CancellationToken ct = default)
    {
        var query = new GetOrchardLayoutVersionsQuery(orchardId, pageNumber, pageSize, cropSeasonId, sourceType);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{orchardId:guid}/versions/{versionId:guid}", Name = "Orchards_GetLayoutVersionById")]
    [ProducesResponseType(typeof(OrchardLayoutVersionDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetLayoutVersionByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid versionId,
        CancellationToken ct)
    {
        var query = new GetOrchardLayoutVersionByIdQuery(orchardId, versionId);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPatch("{orchardId:guid}/versions/{versionId:guid}", Name = "Orchards_UpdateLayoutVersion")]
    [ProducesResponseType(typeof(OrchardLayoutVersionSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateLayoutVersionAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid versionId,
        [FromBody] UpdateOrchardLayoutVersionRequest request,
        CancellationToken ct)
    {
        var command = new UpdateOrchardLayoutVersionCommand(
            orchardId,
            versionId,
            request.VersionName,
            request.Notes);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpDelete("{orchardId:guid}/versions/{versionId:guid}", Name = "Orchards_DeleteLayoutVersion")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteLayoutVersionAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid versionId,
        CancellationToken ct)
    {
        var command = new DeleteOrchardLayoutVersionCommand(orchardId, versionId);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }
}
