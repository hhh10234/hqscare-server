using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;

public sealed record InspectDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, decimal? AcceptedQuantity,
    decimal? RejectedQuantity, string QualityResult, string? Grade, string? RejectionReason,
    decimal? DowngradedQuantity = null, decimal? ReturnedQuantity = null, decimal? DestroyedQuantity = null, string? DestructionReason = null)
    : ICommand<Result<InspectedDeliveryLotResponse>>, IInspectionMutationCommand
{
    public Guid OutputContractId => Guid.Empty;

    // GBR-139: no parts sent means no disposition; the domain decides whether one is required.
    internal static HQSCare.Domain.Entities.RejectionDisposition? Disposition(decimal? downgraded, decimal? returned, decimal? destroyed, string? reason) =>
        downgraded is null && returned is null && destroyed is null
            ? null
            : new HQSCare.Domain.Entities.RejectionDisposition(downgraded ?? 0m, returned ?? 0m, destroyed ?? 0m, reason);
}
