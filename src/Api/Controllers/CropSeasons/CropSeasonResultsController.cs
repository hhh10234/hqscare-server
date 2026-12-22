using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Season results expose the orchard's private finances (UC-082, GBR-04, GBR-102): the role gate admits only Orchard Owners, and the
// handler also checks that the crop season belongs to the caller, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/crop-seasons/{cropSeasonId:guid}/results")]
public sealed class CropSeasonResultsController : ApiControllerBase
{
    [HttpGet(Name = "CropSeasonResults_Get")]
    [ProducesResponseType(typeof(CropSeasonProductionResultsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetCropSeasonResultsQuery(cropSeasonId), ct));
    }
}
