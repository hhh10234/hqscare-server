using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Material consumption is private to the orchard owner (UC-077, GBR-102): the role gate admits only Orchard Owners, and the query
// handler checks that the orchard belongs to the caller and each filter target belongs to the orchard, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/material-consumption")]
public sealed class MaterialConsumptionController : ApiControllerBase
{
    [HttpGet(Name = "MaterialConsumption_Get")]
    [ProducesResponseType(typeof(MaterialConsumptionReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] Guid? cropSeasonId = null,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] Guid? inventoryItemId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetMaterialConsumptionQuery(orchardId, cropSeasonId, zoneId, inventoryItemId, fromDate, toDate, pageNumber, pageSize);
        return HandleResult(await Sender.Send(query, ct));
    }
}
