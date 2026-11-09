using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/inventory-items")]
public sealed class InventoryItemsController : ApiControllerBase
{
    [HttpPost("materials", Name = "InventoryItems_CreateLocalMaterial")]
    [ProducesResponseType(typeof(InventoryItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateLocalMaterialAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateLocalMaterialRequest request,
        CancellationToken ct)
    {
        var command = new CreateLocalMaterialCommand(
            orchardId,
            request.ItemName,
            request.StockUnitId,
            request.ConversionFactor,
            request.PurchasePackage);

        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/inventory-items/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("tools", Name = "InventoryItems_CreateLocalTool")]
    [ProducesResponseType(typeof(InventoryItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateLocalToolAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateLocalToolRequest request,
        CancellationToken ct)
    {
        var command = new CreateLocalToolCommand(
            orchardId,
            request.ItemName,
            request.StockUnitId);

        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/inventory-items/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("{id:guid}", Name = "InventoryItems_GetById")]
    [ProducesResponseType(typeof(InventoryItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid id,
        CancellationToken ct)
    {
        var query = new GetInventoryItemByIdQuery(orchardId, id);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet(Name = "InventoryItems_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<InventoryItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] InventoryItemType? itemType = null,
        [FromQuery] InventoryItemStatus? status = null,
        [FromQuery] string? searchTerm = null,
        CancellationToken ct = default)
    {
        var query = new GetInventoryItemsPagedQuery(
            orchardId,
            pageNumber,
            pageSize,
            itemType,
            status,
            searchTerm);

        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }
}
