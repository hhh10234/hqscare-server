using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;

public sealed record CreateSupplementaryRequestsCommand(Guid OutputContractId, Guid ItemId,
    IReadOnlyList<SupplementaryRecipient> Recipients, DateOnly? DeliveryDeadline, string ResponseInformation, string? Notes)
    : ICommand<Result<SupplementaryBatchResultResponse>>, IContractMutationCommand;

public sealed record SupplementaryRecipient(Guid MemberOrchardId, decimal? AdditionalQuantity);
