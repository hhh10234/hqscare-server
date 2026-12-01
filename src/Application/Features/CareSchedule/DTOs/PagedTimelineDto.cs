using HQSCare.Application.Common.Models;

namespace HQSCare.Application.Features.CareSchedule.DTOs;

public sealed record PagedTimelineDto
{
    public IReadOnlyList<CareScheduleItemDto> Items { get; init; } = [];
    public PaginationMetadata Metadata { get; init; } = null!;
}
