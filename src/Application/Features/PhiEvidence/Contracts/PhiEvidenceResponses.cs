using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.PhiEvidence.Contracts;

public sealed record PhiEvidenceMutationResponse
{
    private readonly Func<string>? _readRowVersion;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid RevisionId { get; init; }
    public int Version { get; init; }
    public PhiEvidenceStatus Status { get; init; }

    public string RowVersion
    {
        get => _readRowVersion?.Invoke() ?? _rowVersion;
        init => _rowVersion = value;
    }

    public PhiEvidenceMutationResponse()
    {
    }

    internal PhiEvidenceMutationResponse(PhiEvidenceDocument evidence, PhiEvidenceRevision revision)
    {
        Id = evidence.Id;
        RevisionId = revision.Id;
        Version = revision.Version;
        Status = revision.Status;
        _readRowVersion = () => Convert.ToBase64String(evidence.RowVersion);
    }
}

public sealed record PhiEvidenceItemResponse(
    Guid Id,
    Guid CropSeasonId,
    Guid ZoneId,
    Guid VarietyId,
    PhiEvidenceKind Kind,
    Guid? DeliveryLotId,
    Guid? InputProductId,
    Guid? TaskResourceId,
    int CurrentVersion,
    PhiEvidenceStatus CurrentStatus);

public sealed record PhiEvidenceRevisionResponse(
    Guid Id,
    int Version,
    DateOnly Date,
    DateOnly? EndDate,
    string SourceReference,
    string SourceContent,
    string Reason,
    Guid? LabelEvidenceRevisionId,
    string? RegistrationCode,
    string? RegistrationVersion,
    string? ApplicationUse,
    string? ApplicationMethod,
    decimal? Dose,
    decimal? MinimumDose,
    decimal? MaximumDose,
    string? DoseUnit,
    int? PreHarvestIntervalDays,
    int? ReEntryIntervalHours,
    PhiEvidenceStatus Status,
    Guid SubmittedBy,
    DateTimeOffset SubmittedAt,
    Guid? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    string? ReviewReason);

public sealed record PhiEvidenceDetailResponse(
    PhiEvidenceItemResponse Evidence,
    string RowVersion,
    IReadOnlyList<PhiEvidenceRevisionResponse> Revisions);
