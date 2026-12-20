using HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;

namespace HQSCare.Application.Features.SupplementaryRequests.Contracts;

public sealed record CreateSupplementaryRequestsBody(IReadOnlyList<SupplementaryRecipient> Recipients,
    DateOnly? DeliveryDeadline, string ResponseInformation, string? Notes);
