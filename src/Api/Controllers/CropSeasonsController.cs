using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;
using HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize]
[Route("api/crop-seasons")]
public sealed class CropSeasonsController : ApiControllerBase
{
    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("/api/zones/{zoneId:guid}/crop-seasons/compare")]
    [ProducesResponseType(typeof(CropSeasonComparisonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CompareCropSeasonsAsync(
        [FromRoute] Guid zoneId,
        [FromQuery] List<Guid> seasonIds,
        CancellationToken cancellationToken = default)
    {
        var query = new CompareCropSeasonsQuery(zoneId, seasonIds);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("{cropSeasonId:guid}/production-summary/preview")]
    [ProducesResponseType(typeof(SeasonProductionSummaryPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetSeasonProductionSummaryPreviewAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetSeasonProductionSummaryPreviewQuery(cropSeasonId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("{cropSeasonId:guid}/production-summary/publish")]
    [ProducesResponseType(typeof(SeasonProductionSummaryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PublishSeasonProductionSummaryAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var command = new PublishSeasonProductionSummaryCommand(cropSeasonId);
        var result = await Sender.Send(command, cancellationToken);
        return HandleCreatedResult(result, $"/api/crop-seasons/{cropSeasonId}/production-summary");
    }

    [HttpGet("{cropSeasonId:guid}/production-summary")]
    [ProducesResponseType(typeof(SeasonProductionSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublishedSeasonProductionSummaryAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPublishedSeasonProductionSummaryQuery(cropSeasonId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }
}
