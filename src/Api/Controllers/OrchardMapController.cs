using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class OrchardMapController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(OrchardMapDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMapAsync(
        [FromQuery] GetOrchardMapRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetOrchardMapQuery(
            request.Layers,
            request.MinLongitude,
            request.MinLatitude,
            request.MaxLongitude,
            request.MaxLatitude);

        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("search")]
    [ProducesResponseType(typeof(MapSearchResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SearchAsync(
        [FromQuery] SearchOrchardObjectsRequest request,
        CancellationToken cancellationToken)
    {
        var query = new SearchOrchardObjectsQuery(
            request.SearchTerm,
            request.ZoneId,
            request.RowId,
            request.VarietyId,
            request.LifecycleStatuses,
            request.ObjectTypes,
            request.IsEmptyPosition,
            request.FruitTypeId,
            HasObsoleteFruitTypeQuery: Request.Query.ContainsKey("fruitType"));

        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }
}
