using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;

internal sealed class CreateLocalMaterialCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IUnitRepository unitRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider timeProvider)
    : IRequestHandler<CreateLocalMaterialCommand, Result<LocalInventoryItemDto>>
{
    public async Task<Result<LocalInventoryItemDto>> Handle(
        CreateLocalMaterialCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<LocalInventoryItemDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var unit = await unitRepository.GetByIdAsync(request.StockUnitId, ct);
        if (unit is null)
        {
            return Result.Failure<LocalInventoryItemDto>(UnitErrors.NotFound(request.StockUnitId));
        }

        if (unit.Status != MasterDataStatus.Active)
        {
            return Result.Failure<LocalInventoryItemDto>(InventoryItemErrors.StockUnitInactive);
        }

        if (request.PurchasePackageUnitId.HasValue)
        {
            var packageUnitCheck = await InventoryItemReferenceRules.CheckPackageUnitAsync(
                unitRepository, request.PurchasePackageUnitId.Value, ct);
            if (packageUnitCheck.IsFailure)
            {
                return Result.Failure<LocalInventoryItemDto>(packageUnitCheck.Error);
            }
        }

        var factor = request.ConversionFactor ?? 1.0m;
        var createResult = InventoryItem.CreateConsumableMaterial(
            memberOrchardId: request.OrchardId,
            itemName: request.ItemName,
            stockUnitId: request.StockUnitId,
            conversionFactor: factor,
            inputProductId: null,
            purchasePackageUnitId: request.PurchasePackageUnitId);

        if (createResult.IsFailure)
        {
            return Result.Failure<LocalInventoryItemDto>(createResult.Error);
        }

        var item = createResult.Value;
        var nameCheck = await InventoryItemReferenceRules.CheckDuplicateNameAsync(
            inventoryItemRepository, request.OrchardId, item.ItemName, excludedItemId: null, ct);
        if (nameCheck.IsFailure)
        {
            return Result.Failure<LocalInventoryItemDto>(nameCheck.Error);
        }

        await inventoryItemRepository.AddAsync(item, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            MemberOrchardId = item.MemberOrchardId,
            ItemType = item.ItemType.ToString(),
            ItemName = item.ItemName,
            StockUnitId = item.StockUnitId,
            ConversionFactor = item.ConversionFactor,
            PurchasePackage = item.PurchasePackage,
            PurchasePackageUnitId = item.PurchasePackageUnitId,
            Status = item.Status.ToString()
        });

        var history = ChangeHistory.Create(
            entityType: "InventoryItem",
            entityId: item.Id,
            action: "Create",
            changedFields: "MemberOrchardId,ItemType,ItemName,StockUnitId,ConversionFactor,PurchasePackage,PurchasePackageUnitId,Status",
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new LocalInventoryItemDto(
            id: item.Id,
            memberOrchardId: item.MemberOrchardId,
            itemType: item.ItemType,
            itemName: item.ItemName,
            stockUnitId: item.StockUnitId,
            stockUnitCode: unit.Code,
            stockUnitName: unit.Name,
            conversionFactor: item.ConversionFactor,
            purchasePackage: item.PurchasePackage,
            purchasePackageUnitId: item.PurchasePackageUnitId,
            onHandQuantity: item.OnHandQuantity,
            reservedQuantity: item.ReservedQuantity,
            availableQuantity: item.AvailableQuantity,
            materialAvailableQuantity: item.MaterialAvailableQuantity,
            status: item.Status,
            rowVersionProvider: () => RowVersionHelper.ToBase64(item.RowVersion)));
    }
}
