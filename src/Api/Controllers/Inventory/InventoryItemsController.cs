using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Commands.CreateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;
using HQSCare.Application.Features.InventoryItems.Commands.CorrectMaterialReceiptPrice;
using HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;
using HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Api.Controllers;

// Orchard inventory is private to its owner (UC-068, GBR-81): the role gate here only admits Orchard Owners, and every
// handler also checks that the orchard belongs to the caller, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/inventory-items")]
public sealed class InventoryItemsController : ApiControllerBase
{
    [HttpGet(Name = "InventoryItems_GetItems")]
    [ProducesResponseType(typeof(PaginatedList<InventoryItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetItemsAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? searchTerm = null,
        [FromQuery] InventoryItemType? itemType = null,
        [FromQuery] InventoryItemStatus? status = null,
        [FromQuery] InventoryItemSortField? sortBy = null,
        [FromQuery] SortDirection? sortDirection = null,
        CancellationToken ct = default)
    {
        var query = new GetInventoryItemsQuery(orchardId, pageNumber, pageSize, searchTerm, itemType, status, sortBy, sortDirection);
        return HandleResult(await Sender.Send(query, ct));
    }

    [HttpGet("{itemId:guid}", Name = "InventoryItems_GetItem")]
    [ProducesResponseType(typeof(InventoryItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetItemAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetInventoryItemQuery(orchardId, itemId), ct));
    }

    [HttpGet("{itemId:guid}/movements", Name = "InventoryItems_GetMovements")]
    [ProducesResponseType(typeof(PaginatedList<InventoryMovementResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMovementsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetInventoryMovementsQuery(orchardId, itemId, fromDate, toDate, pageNumber, pageSize);
        return HandleResult(await Sender.Send(query, ct));
    }

    [HttpPost(Name = "InventoryItems_CreateItem")]
    [ProducesResponseType(typeof(CreateInventoryItemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateItemAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateInventoryItemRequest request,
        CancellationToken ct)
    {
        var command = new CreateInventoryItemCommand(
            orchardId, request.ItemType, request.ItemName, request.StockUnitId, request.InputProductId,
            request.PurchasePackageUnitId, request.ConversionFactor);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/inventory-items/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("materials", Name = "InventoryItems_CreateLocalMaterial")]
    [ProducesResponseType(typeof(LocalInventoryItemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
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
            request.PurchasePackageUnitId);

        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/inventory-items/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("tools", Name = "InventoryItems_CreateLocalTool")]
    [ProducesResponseType(typeof(LocalInventoryItemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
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

    [HttpPut("{itemId:guid}", Name = "InventoryItems_UpdateItem")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateItemAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] UpdateInventoryItemRequest request,
        CancellationToken ct)
    {
        var command = new UpdateInventoryItemCommand(
            orchardId, itemId, request.ItemName, request.StockUnitId, request.InputProductId, request.PurchasePackageUnitId,
            request.ConversionFactor, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPut("{itemId:guid}/status", Name = "InventoryItems_UpdateItemStatus")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateItemStatusAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] UpdateInventoryItemStatusRequest request,
        CancellationToken ct)
    {
        var command = new UpdateInventoryItemStatusCommand(orchardId, itemId, request.IsActive, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPost("{itemId:guid}/receipts", Name = "InventoryItems_RecordMaterialReceipt")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordMaterialReceiptAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] RecordMaterialStockReceiptRequest request,
        CancellationToken ct)
    {
        var command = new RecordMaterialStockReceiptCommand(
            orchardId, itemId, request.ReceivedAt, request.PackageQuantity, request.PackagePrice,
            request.SourceType, request.Note, request.PackageUnitId, request.QuantityPerPackage, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPost("{itemId:guid}/receipts/{receiptId:guid}/price-correction", Name = "InventoryItems_CorrectReceiptPrice")]
    [ActionName("CorrectReceiptPrice")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CorrectReceiptPriceAsync(Guid orchardId, Guid itemId, Guid receiptId,
        [FromBody] CorrectMaterialReceiptPriceRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new CorrectMaterialReceiptPriceCommand(
            orchardId, itemId, receiptId, request.PackagePrice, request.Reason, request.RowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost("{itemId:guid}/tool-purchases", Name = "InventoryItems_RecordToolPurchase")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordToolPurchaseAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] RecordToolPurchaseRequest request,
        CancellationToken ct)
    {
        var command = new RecordToolPurchaseCommand(
            orchardId, itemId, request.PurchasedAt, request.Quantity, request.Amount,
            request.Note, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPost("{itemId:guid}/adjustments", Name = "InventoryItems_RecordStockAdjustment")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordStockAdjustmentAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] RecordStockAdjustmentRequest request,
        CancellationToken ct)
    {
        var command = new RecordStockAdjustmentCommand(
            orchardId, itemId, request.PhysicalQuantity, request.Reason, request.Note, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPost("{itemId:guid}/tool-status-changes", Name = "InventoryItems_RecordToolStatusChange")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordToolStatusChangeAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid itemId,
        [FromBody] RecordToolStatusChangeRequest request,
        CancellationToken ct)
    {
        var command = new RecordToolStatusChangeCommand(
            orchardId, itemId, request.Quantity, request.FromStatus, request.ToStatus, request.Note, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }
}
