namespace HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;

public sealed class CareTaskPhotoCompletionContext
{
    public bool HasPendingCompletion { get; private set; }

    public Guid TaskId { get; private set; }

    public Guid OwnerId { get; private set; }

    public IReadOnlyList<Guid> PhotoAttachmentIds { get; private set; } = [];

    public void MarkPending(Guid taskId, Guid ownerId, IReadOnlyList<Guid> photoAttachmentIds)
    {
        if (taskId == Guid.Empty)
        {
            throw new ArgumentException("Task identifier cannot be empty Guid.", nameof(taskId));
        }

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner identifier cannot be empty Guid.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(photoAttachmentIds);
        if (photoAttachmentIds.Count == 0)
        {
            throw new ArgumentException("At least one photo attachment ID is required.", nameof(photoAttachmentIds));
        }

        TaskId = taskId;
        OwnerId = ownerId;
        PhotoAttachmentIds = [.. photoAttachmentIds];
        HasPendingCompletion = true;
    }

    public void Clear()
    {
        HasPendingCompletion = false;
        TaskId = Guid.Empty;
        OwnerId = Guid.Empty;
        PhotoAttachmentIds = [];
    }
}
