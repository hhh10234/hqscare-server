namespace HQSCare.Application.Features.OutputContracts.DTOs;

// PreviousValues/NewValues are JSON snapshots of the contract header and items.
public sealed record ContractAmendmentDto(Guid Id, Guid ActorId, string? ActorName, DateTimeOffset OccurredAt, string Reason,
    string PreviousValues, string NewValues, Guid? AppendixAttachmentId);
