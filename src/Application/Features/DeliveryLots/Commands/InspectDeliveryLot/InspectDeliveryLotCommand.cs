using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;

public sealed record InspectDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, decimal? AcceptedQuantity,
    decimal? RejectedQuantity, string QualityResult, string? Grade, string? RejectionReason)
    : ICommand<Result<InspectedDeliveryLotDto>>, IInspectionMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}

public sealed record InspectedDeliveryLotDto
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public decimal AcceptedQuantity { get; }
    public decimal RejectedQuantity { get; }
    public DeliveryLotStatus Status { get; } = DeliveryLotStatus.Inspected;
    public byte[] RowVersion => _version();
    public InspectedDeliveryLotDto(Guid id, decimal acceptedQuantity, decimal rejectedQuantity, Func<byte[]> version)
    {
        Id = id;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        _version = version;
    }
}
