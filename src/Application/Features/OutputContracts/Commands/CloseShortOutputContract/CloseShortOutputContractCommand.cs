using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;

public sealed record CloseShortOutputContractCommand(Guid Id, byte[] RowVersion, string? Reason, DateOnly? HandoverDate,
    IReadOnlyList<BuyerDeliveryInput> BuyerDeliveries, IReadOnlyList<Guid> FinalUploadIds, Guid? PrimaryFinalUploadId,
    IReadOnlyDictionary<string, string> UploadRowVersions)
    : ICommand<Result<OutputContractDetailResponse>>, IContractMutationCommand
{
    public Guid OutputContractId => Id;
}
