using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class ExpectedCare : BaseEntity
{
    private readonly List<VerifiedCareOccurrence> _verifiedOccurrences = [];

    private ExpectedCare()
    {
    }

    private ExpectedCare(
        Guid id,
        Guid cropSeasonStageId,
        Guid careActionId,
        DateOnly expectedDate,
        CareEnforcementLevel enforcementLevel,
        Guid? assignedOwnerUserId,
        DateOnly dueWindowStart,
        DateOnly dueWindowEnd)
        : base(id)
    {
        CropSeasonStageId = cropSeasonStageId;
        CareActionId = careActionId;
        ExpectedDate = expectedDate;
        EnforcementLevel = enforcementLevel;
        AssignedOwnerUserId = assignedOwnerUserId;
        DueWindowStart = dueWindowStart;
        DueWindowEnd = dueWindowEnd;
        ComplianceStatus = ExpectedCareComplianceStatus.Planned;
        OccurrenceNumber = 1;
        HasFullOccurrenceHistory = true;
    }

    public int OccurrenceNumber { get; private set; }

    public bool HasFullOccurrenceHistory { get; private set; }

    public Guid? VerifiedCareTaskId { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<VerifiedCareOccurrence> VerifiedOccurrences => _verifiedOccurrences.AsReadOnly();

    public Guid CropSeasonStageId { get; private set; }

    public Guid CareActionId { get; private set; }

    public DateOnly ExpectedDate { get; private set; }

    public CareEnforcementLevel EnforcementLevel { get; private set; } = CareEnforcementLevel.Mandatory;

    public Guid? AssignedOwnerUserId { get; private set; }

    public DateOnly DueWindowStart { get; private set; }

    public DateOnly DueWindowEnd { get; private set; }

    public ExpectedCareComplianceStatus ComplianceStatus { get; private set; } = ExpectedCareComplianceStatus.Planned;

    public CropSeasonStage? CropSeasonStage { get; private set; }

    public CareAction? CareAction { get; private set; }

    public User? AssignedOwnerUser { get; private set; }

    internal static ExpectedCare Create(
        Guid cropSeasonStageId,
        Guid careActionId,
        DateOnly expectedDate,
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Mandatory,
        Guid? assignedOwnerUserId = null,
        int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays)
    {
        var windowEnd = expectedDate.AddDays(Math.Max(0, allowedToleranceDays));
        var normalizedOwnerId = assignedOwnerUserId is null || assignedOwnerUserId.Value == Guid.Empty
            ? null
            : assignedOwnerUserId;
        return new ExpectedCare(
            Guid.NewGuid(),
            cropSeasonStageId,
            careActionId,
            expectedDate,
            enforcementLevel,
            normalizedOwnerId,
            dueWindowStart: expectedDate,
            dueWindowEnd: windowEnd);
    }

    public bool IsWithinDueWindow(DateOnly date) =>
        DueWindowStart != default && date >= DueWindowStart && date <= DueWindowEnd;

    internal bool TryChangeProtocol(CareAction action)
    {
        if (ComplianceStatus == ExpectedCareComplianceStatus.ExceptionPending ||
            !HQSCare.Domain.Services.CarePlanDates.CanSetDueWindow(ExpectedDate, action.AllowedToleranceDays))
        {
            return false;
        }

        CareActionId = action.Id;
        CareAction = action;
        EnforcementLevel = action.EnforcementLevel;
        UpdateDate(ExpectedDate, action.AllowedToleranceDays);
        return true;
    }

    public void UpdateDate(DateOnly newDate, int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays)
    {
        var newDueDate = newDate.AddDays(Math.Max(0, allowedToleranceDays));
        if ((newDate != ExpectedDate || newDueDate != DueWindowEnd)
            && ComplianceStatus == ExpectedCareComplianceStatus.Verified)
        {
            OpenNextOccurrence();
        }

        ExpectedDate = newDate;
        DueWindowStart = newDate;
        DueWindowEnd = newDueDate;
    }

    public void AdvanceRecurringCycle(DateOnly nextExpectedDate, int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays)
    {
        OpenNextOccurrence();
        ExpectedDate = nextExpectedDate;
        DueWindowStart = nextExpectedDate;
        DueWindowEnd = nextExpectedDate.AddDays(Math.Max(0, allowedToleranceDays));
    }

    public void ReassignOpenWork(Guid recipient)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(recipient, Guid.Empty);
        if (ComplianceStatus != ExpectedCareComplianceStatus.Verified && !VerifiedCareTaskId.HasValue)
        {
            AssignedOwnerUserId = recipient;
        }
    }

    public void MarkTaskScheduled()
    {
        if (ComplianceStatus is ExpectedCareComplianceStatus.Planned or ExpectedCareComplianceStatus.ExceptionPending)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.TaskScheduled;
        }
    }

    public void MarkInProgress()
    {
        if (ComplianceStatus is ExpectedCareComplianceStatus.Planned
            or ExpectedCareComplianceStatus.TaskScheduled
            or ExpectedCareComplianceStatus.ExceptionPending)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.InProgress;
        }
    }

    public bool MarkVerified(Guid careTaskId, int? occurrenceNumber)
    {
        if (OccurrenceNumber != occurrenceNumber.GetValueOrDefault()
            || ComplianceStatus == ExpectedCareComplianceStatus.Verified)
        {
            return false;
        }

        VerifiedCareTaskId = careTaskId;
        ComplianceStatus = ExpectedCareComplianceStatus.Verified;
        return true;
    }

    private void OpenNextOccurrence()
    {
        if (EnforcementLevel == CareEnforcementLevel.Mandatory
            && ComplianceStatus == ExpectedCareComplianceStatus.Verified)
        {
            _verifiedOccurrences.Add(new VerifiedCareOccurrence(this));
        }

        OccurrenceNumber++;
        VerifiedCareTaskId = null;
        ComplianceStatus = ExpectedCareComplianceStatus.Planned;
    }

    public void RevertToPlanned()
    {
        if (ComplianceStatus is ExpectedCareComplianceStatus.TaskScheduled
            or ExpectedCareComplianceStatus.InProgress
            or ExpectedCareComplianceStatus.ExceptionPending)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.Planned;
        }
    }

    public void MarkExceptionPending()
    {
        if (ComplianceStatus != ExpectedCareComplianceStatus.Verified)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.ExceptionPending;
        }
    }

    public void MarkExceptionApproved()
    {
        if (ComplianceStatus != ExpectedCareComplianceStatus.Verified)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.ExceptionApproved;
        }
    }

    internal void HoldApprovedException()
    {
        if (ComplianceStatus == ExpectedCareComplianceStatus.ExceptionApproved)
        {
            ComplianceStatus = ExpectedCareComplianceStatus.Planned;
        }
    }

    public bool IsOverdue(DateOnly todayInVietnam) =>
        ComplianceStatus is not (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved)
        && todayInVietnam > DueWindowEnd;
}
