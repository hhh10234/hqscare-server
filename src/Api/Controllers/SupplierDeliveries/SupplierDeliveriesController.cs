using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveries;
using HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDelivery;
using HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;
using HQSCare.Application.Features.InputCoordination.Commands.CreateSupplierDelivery;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
[Route("api/input-campaigns/{campaignId:guid}/supplier-deliveries")]
public sealed class SupplierDeliveriesController : ApiControllerBase
{
    [HttpGet(Name = "SupplierDeliveries_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<SupplierDeliveryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveriesQuery(campaignId, pageNumber, pageSize), ct));
    }

    [HttpGet("{id:guid}", Name = "SupplierDeliveries_GetById")]
    [ProducesResponseType(typeof(SupplierDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid campaignId, [FromRoute] Guid id, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveryQuery(campaignId, id), ct));
    }

    [HttpGet("{id:guid}/lines", Name = "SupplierDeliveries_GetLinesPaged")]
    [ProducesResponseType(typeof(PaginatedList<SupplierDeliveryLineResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLinesPagedAsync(
        [FromRoute] Guid campaignId,
        [FromRoute] Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveryLinesQuery(campaignId, id, pageNumber, pageSize), ct));
    }

    [HttpPost(Name = "SupplierDeliveries_Create")]
    [ProducesResponseType(typeof(CoordinationResourceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync([FromRoute] Guid campaignId, [FromBody] CreateSupplierDeliveryInput body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateSupplierDeliveryCommand(campaignId, body), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return HandleCreatedResult(result, $"/api/input-campaigns/{campaignId}/supplier-deliveries/{result.Value.Id}");
    }
}
