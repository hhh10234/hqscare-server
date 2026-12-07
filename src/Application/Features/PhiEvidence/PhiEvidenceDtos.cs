using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.PhiEvidence;

public sealed record PhiEvidenceInput(
    DateOnly? Date,
    DateOnly? EndDate,
    string? SourceReference,
    string? SourceContent,
    string? Reason,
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
    bool? ReEntryApplies)
{
    internal PhiEvidenceContent ToDomain() => new(
        Date!.Value, EndDate, SourceReference!.Trim(), SourceContent!.Trim(), Reason!.Trim(), LabelEvidenceRevisionId,
        RegistrationCode?.Trim(), RegistrationVersion?.Trim(), ApplicationUse?.Trim(), ApplicationMethod?.Trim(),
        Dose, MinimumDose, MaximumDose, DoseUnit?.Trim(), PreHarvestIntervalDays, ReEntryIntervalHours);
}

public sealed record PhiEvidenceMutationDto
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

    public PhiEvidenceMutationDto()
    {
    }

    internal PhiEvidenceMutationDto(PhiEvidenceDocument evidence, PhiEvidenceRevision revision)
    {
        Id = evidence.Id;
        RevisionId = revision.Id;
        Version = revision.Version;
        Status = revision.Status;
        _readRowVersion = () => Convert.ToBase64String(evidence.RowVersion);
    }
}

public sealed record PhiEvidenceItemDto(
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

public sealed record PhiEvidenceRevisionDto(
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

public sealed record PhiEvidenceDetailDto(
    PhiEvidenceItemDto Evidence,
    string RowVersion,
    IReadOnlyList<PhiEvidenceRevisionDto> Revisions);

public sealed record PhiEvidenceScope(Guid CropSeasonId, Guid ZoneId, Guid OrchardId, Guid VarietyId, DateOnly StartDate);
