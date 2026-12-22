using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;

internal sealed class CreateLocalToolCommandHandler(
    LocalInventoryItemCreation creation)
    : IRequestHandler<CreateLocalToolCommand, Result<LocalInventoryItemResponse>>
{
    public async Task<Result<LocalInventoryItemResponse>> Handle(CreateLocalToolCommand request, CancellationToken ct)
    {
        var stockUnit = await creation.LoadStockUnitAsync(request.OrchardId, request.StockUnitId, ct);
        if (stockUnit.IsFailure)
        {
            return Result.Failure<LocalInventoryItemResponse>(stockUnit.Error);
        }

        var result = InventoryItem.CreateReusableTool(
            request.OrchardId, request.ItemName, request.StockUnitId, inputProductId: null);
        if (result.IsFailure)
        {
            return Result.Failure<LocalInventoryItemResponse>(result.Error);
        }

        var item = result.Value;
        var newValues = JsonSerializer.Serialize(new
        {
            item.MemberOrchardId,
            ItemType = item.ItemType.ToString(),
            item.ItemName,
            item.StockUnitId,
            item.ConversionFactor,
            Status = item.Status.ToString()
        });

        return await creation.PersistAsync(item, stockUnit.Value,
            "MemberOrchardId,ItemType,ItemName,StockUnitId,ConversionFactor,Status",
            newValues, ct);
    }
}
