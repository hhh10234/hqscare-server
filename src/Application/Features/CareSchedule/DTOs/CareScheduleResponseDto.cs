namespace HQSCare.Application.Features.CareSchedule.DTOs;

public sealed record CareScheduleResponseDto
{
    public Guid OrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public Guid? CropSeasonId { get; init; }
    public string? CropSeasonName { get; init; }
    public bool? HasSeasonalPlan { get; init; }
    public DateOnly AsOfDate { get; init; }
    public CareScheduleSummaryDto SummaryMetrics { get; init; } = null!;
    public PagedTimelineDto PagedTimeline { get; init; } = null!;
}
