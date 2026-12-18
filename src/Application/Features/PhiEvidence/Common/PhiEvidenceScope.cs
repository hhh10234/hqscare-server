namespace HQSCare.Application.Features.PhiEvidence.Common;

public sealed record PhiEvidenceScope(Guid CropSeasonId, Guid ZoneId, Guid OrchardId, Guid VarietyId, DateOnly StartDate);
