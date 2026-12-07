using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.DeliveryLots.DTOs;

public sealed record DeliveryLotMutationDto
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public DeliveryLotStatus Status { get; }
    public decimal DeliveredQuantity { get; }
    public byte[] RowVersion => _version();
    public DeliveryLotMutationDto(Guid id, DeliveryLotStatus status, decimal deliveredQuantity, Func<byte[]> version)
    {
        Id = id;
        Status = status;
        DeliveredQuantity = deliveredQuantity;
        _version = version;
    }
}
