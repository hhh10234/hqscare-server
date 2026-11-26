using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;

public sealed record CreateSupplementaryRequestsCommand(Guid OutputContractId, Guid ItemId,
    IReadOnlyList<SupplementaryRecipient> Recipients, DateOnly? DeliveryDeadline, string ResponseInformation, string? Notes)
    : ICommand<Result<SupplementaryBatchResultDto>>, IContractMutationCommand;
public sealed record SupplementaryRecipient(Guid MemberOrchardId, decimal? AdditionalQuantity);
public sealed record SupplementaryBatchItemDto(Guid Id, Guid MemberOrchardId, decimal AdditionalQuantity);
public sealed record SupplementaryBatchResultDto(IReadOnlyList<SupplementaryBatchItemDto> Items);
