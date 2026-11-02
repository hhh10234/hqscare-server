using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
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
}
