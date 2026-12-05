using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateInventoryItem;

internal sealed class CreateInventoryItemCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IUnitRepository unitRepository,
    IInputProductRepository productRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateInventoryItemCommand, Result<CreateInventoryItemResponseDto>>
{
    public async Task<Result<CreateInventoryItemResponseDto>> Handle(
        CreateInventoryItemCommand request, CancellationToken cancellationToken)
    {
        var itemType = request.ItemType ?? throw new InvalidOperationException("Item type is required.");

        // Inventory belongs to the orchard owner only (GBR-81); another owner's orchard reads as not found.
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateInventoryItemResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        // Tools are tracked by type and quantity only and are not part of the shared product catalog (GBR-82).
        if (itemType == InventoryItemType.ReusableTool
            && (request.InputProductId.HasValue
                || request.PurchasePackageUnitId.HasValue
                || (request.ConversionFactor.HasValue && request.ConversionFactor.Value != 1.0m)))
        {
            return Result.Failure<CreateInventoryItemResponseDto>(InventoryItemErrors.InvalidItemType);
        }

        var unitCheck = await InventoryItemReferenceRules.CheckStockUnitAsync(
            unitRepository, request.StockUnitId, cancellationToken);
        if (unitCheck.IsFailure)
        {
            return Result.Failure<CreateInventoryItemResponseDto>(unitCheck.Error);
        }

        if (request.PurchasePackageUnitId.HasValue)
        {
            var packageUnitCheck = await InventoryItemReferenceRules.CheckPackageUnitAsync(
                unitRepository, request.PurchasePackageUnitId.Value, cancellationToken);
            if (packageUnitCheck.IsFailure)
            {
                return Result.Failure<CreateInventoryItemResponseDto>(packageUnitCheck.Error);
            }
        }

        if (request.InputProductId.HasValue)
        {
            var productCheck = await InventoryItemReferenceRules.CheckInputProductAsync(
                productRepository, itemRepository, orchard.Id, request.InputProductId.Value, excludedItemId: null,
                cancellationToken);
            if (productCheck.IsFailure)
            {
                return Result.Failure<CreateInventoryItemResponseDto>(productCheck.Error);
            }
        }

        var created = itemType == InventoryItemType.ReusableTool
            ? InventoryItem.CreateReusableTool(orchard.Id, request.ItemName, request.StockUnitId)
            : InventoryItem.CreateConsumableMaterial(
                orchard.Id, request.ItemName, request.StockUnitId, request.ConversionFactor ?? 1.0m,
                request.InputProductId, purchasePackageUnitId: request.PurchasePackageUnitId);
        if (created.IsFailure)
        {
            return Result.Failure<CreateInventoryItemResponseDto>(created.Error);
        }

        var item = created.Value;
        var nameCheck = await InventoryItemReferenceRules.CheckDuplicateNameAsync(
            itemRepository, orchard.Id, item.ItemName, excludedItemId: null, cancellationToken);
        if (nameCheck.IsFailure)
        {
            return Result.Failure<CreateInventoryItemResponseDto>(nameCheck.Error);
        }
        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem),
            entityId: item.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(InventoryItemSnapshot.Of(item)),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await itemRepository.AddAsync(item, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateInventoryItemResponseDto(item.Id));
    }
}
