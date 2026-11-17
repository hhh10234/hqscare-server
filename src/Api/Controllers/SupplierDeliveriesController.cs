using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.DTOs;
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
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(PaginatedList<SupplierDeliveryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync([FromRoute] Guid campaignId, [FromQuery] InputCoordinationPage page, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveriesQuery(campaignId, page), ct));
    }

    [HttpGet("{id:guid}", Name = "SupplierDeliveries_GetById")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(SupplierDeliveryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid campaignId, [FromRoute] Guid id, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveryQuery(campaignId, id), ct));
    }

    [HttpGet("{id:guid}/lines", Name = "SupplierDeliveries_GetLinesPaged")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(PaginatedList<SupplierDeliveryLineDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLinesPagedAsync([FromRoute] Guid campaignId, [FromRoute] Guid id, [FromQuery] InputCoordinationPage page, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetSupplierDeliveryLinesQuery(campaignId, id, page), ct));
    }

    [HttpPost(Name = "SupplierDeliveries_Create")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CoordinationResourceDto), StatusCodes.Status201Created)]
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
