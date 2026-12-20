using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogFruitTypes;
using HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogVarieties;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class CropCatalogController : ApiControllerBase
{
    [HttpGet("~/api/crop-catalog/fruit-types")]
    [ProducesResponseType(typeof(PaginatedList<CropCatalogFruitTypeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetFruitTypesAsync(
        [FromQuery] GetCropCatalogFruitTypesQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/crop-catalog/varieties")]
    [ProducesResponseType(typeof(CropCatalogVarietyPageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetVarietiesAsync(
        [FromQuery] GetCropCatalogVarietiesQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }
}
