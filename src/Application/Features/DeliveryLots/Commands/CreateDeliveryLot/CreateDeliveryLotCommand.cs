using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;

public sealed record CreateDeliveryLotCommand(Guid OrchardId, string LotCode, Guid SupplyRequestItemId,
    Guid CropSeasonId, Guid ZoneId, Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly? DeliveryDate,
    decimal? DeliveredQuantity, string DeliveryInformation, string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false)
    : ICommand<Result<CreatedDeliveryLotDto>>, IDeliveryMutationCommand, IPhiSeasonMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}

public sealed record CreatedDeliveryLotDto
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public string LotCode { get; }
    public decimal DeliveredQuantity { get; }
    public HQSCare.Domain.Enums.DeliveryLotStatus Status { get; init; } = HQSCare.Domain.Enums.DeliveryLotStatus.Delivered;
    public byte[] RowVersion => _version();
    public CreatedDeliveryLotDto(Guid id, string lotCode, decimal deliveredQuantity, Func<byte[]> version)
    {
        Id = id;
        LotCode = lotCode;
        DeliveredQuantity = deliveredQuantity;
        _version = version;
    }
}
