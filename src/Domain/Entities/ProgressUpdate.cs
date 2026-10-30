using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class ProgressUpdate : BaseEntity
{
    private ProgressUpdate()
    {
    }

    private ProgressUpdate(
        Guid id,
        Guid careTaskId,
        Guid? workerId,
        DateTimeOffset updateTime,
        string note,
        ProgressIssue issueFlag)
        : base(id)
    {
        CareTaskId = careTaskId;
        WorkerId = workerId;
        UpdateTime = updateTime;
        Note = note.Trim();
        IssueFlag = issueFlag;
    }

    public const int MaxNoteLength = 1000;

    public Guid CareTaskId { get; private set; }

    public Guid? WorkerId { get; private set; }

    public DateTimeOffset UpdateTime { get; private set; }

    public string Note { get; private set; } = string.Empty;

    public ProgressIssue IssueFlag { get; private set; } = ProgressIssue.None;

    public CareTask? CareTask { get; private set; }

    public Worker? Worker { get; private set; }

    internal static Result<ProgressUpdate> Create(
        Guid careTaskId,
        Guid? workerId,
        DateTimeOffset updateTime,
        string note,
        ProgressIssue issueFlag = ProgressIssue.None)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return Result.Failure<ProgressUpdate>(CareTaskErrors.TreatmentRequired);
        }

        if (!Enum.IsDefined(issueFlag))
        {
            return Result.Failure<ProgressUpdate>(CareTaskErrors.InvalidStatusTransition);
        }

        var trimmedNote = note.Trim();
        if (trimmedNote.Length > MaxNoteLength)
        {
            trimmedNote = trimmedNote[..MaxNoteLength];
        }

        return Result.Success(new ProgressUpdate(
            Guid.NewGuid(),
            careTaskId,
            workerId,
            updateTime,
            trimmedNote,
            issueFlag));
    }
}
