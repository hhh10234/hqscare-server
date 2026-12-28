namespace HQSCare.Application.Features.DeliveryLots.Contracts;

public sealed record DeliveryHoldRequest(Guid RequestId, Guid? AssignedVerifierId, string? Reason, string? ReleaseReference);

public sealed record DeliveryHoldResponse(
    Guid RequestId, string Reason, DateTimeOffset HeldAt, DateTimeOffset? ReleasedAt, bool CanRelease);
