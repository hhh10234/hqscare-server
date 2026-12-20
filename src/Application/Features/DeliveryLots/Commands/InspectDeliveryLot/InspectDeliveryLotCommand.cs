using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;

public sealed record InspectDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, decimal? AcceptedQuantity,
    decimal? RejectedQuantity, string QualityResult, string? Grade, string? RejectionReason,
    decimal? DowngradedQuantity = null, decimal? ReturnedQuantity = null, decimal? DestroyedQuantity = null, string? DestructionReason = null)
    : ICommand<Result<InspectedDeliveryLotDto>>, IInspectionMutationCommand
{
    public Guid OutputContractId => Guid.Empty;

    // GBR-139: no parts sent means no disposition; the domain decides whether one is required.
    internal static HQSCare.Domain.Entities.RejectionDisposition? Disposition(decimal? downgraded, decimal? returned, decimal? destroyed, string? reason) =>
        downgraded is null && returned is null && destroyed is null
            ? null
            : new HQSCare.Domain.Entities.RejectionDisposition(downgraded ?? 0m, returned ?? 0m, destroyed ?? 0m, reason);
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
