namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CompleteCareTaskRequestDto(
    IReadOnlyList<Guid> PhotoAttachmentIds,
    string? CompletionNotes,
    string RowVersion);
