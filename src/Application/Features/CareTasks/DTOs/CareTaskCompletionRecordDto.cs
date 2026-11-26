namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CareTaskCompletionRecordDto
{
    public required DateTimeOffset CompletedAt { get; init; }
    public Guid? CompletedByWorkerId { get; init; }
    public string? CompletionNotes { get; init; }
    public required IReadOnlyList<CareTaskPhotoAttachmentDto> Photos { get; init; }
    public string? ReworkReason { get; init; }
    public DateTimeOffset? ReworkRequestedAt { get; init; }
    public Guid? ReworkRequestedByUserId { get; init; }
}
