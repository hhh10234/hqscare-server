using System.Text.Json.Serialization;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateCropSeasonRequest(
    Guid ZoneId, Guid VarietyId, Guid CurrentLifecycleStageId, Guid BaselineLifecycleId,
    Guid InitialSeasonalStageId, string SeasonName, DateOnly StartDate, DateOnly? EndDate, string RowVersion);

public sealed record CloseCropSeasonRequest(DateOnly EndDate, string RowVersion);

public sealed record CloseCropSeasonResponse(Guid LayoutVersionId);

public sealed record CancelCropSeasonRequest(string Reason, string RowVersion);

// FE-02 AMENDMENT-v0.14: everything together, or nothing to clear the estimate. PreviousYieldKg is used only when the system holds no earlier season
// of the zone and variety.
public sealed record SetExpectedYieldRequest(YieldOutlook? Outlook, decimal? PreviousYieldKg, DateOnly? HarvestFrom, DateOnly? HarvestTo, string? RowVersion);
