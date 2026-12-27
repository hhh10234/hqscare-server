using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.SetDeliverySchedule;

// UC-101, GBR-155: replaces the delivery tranches of one contract item.
public sealed record SetDeliveryScheduleCommand(Guid Id, Guid ContractItemId, byte[] RowVersion, IReadOnlyList<DeliveryTrancheBody> Tranches)
    : ICommand<Result<OutputContractDetailResponse>>, IContractMutationCommand
{
    public Guid OutputContractId => Id;
}
