using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateCropSeasonRequest(
    Guid ZoneId, Guid VarietyId, Guid CurrentLifecycleStageId, Guid BaselineLifecycleId,
    Guid InitialSeasonalStageId, string SeasonName, DateOnly StartDate, DateOnly? EndDate, string RowVersion);

public sealed record CloseCropSeasonRequest(DateOnly EndDate, string RowVersion);

public sealed record CloseCropSeasonResponse(Guid LayoutVersionId);

public sealed record CancelCropSeasonRequest(string Reason, string RowVersion);

// FE-02 AMENDMENT-v0.9 §6: all three values, or none of them to clear the estimate.
public sealed record SetExpectedYieldRequest(decimal? ExpectedYieldKg, DateOnly? HarvestFrom, DateOnly? HarvestTo, string? RowVersion);
