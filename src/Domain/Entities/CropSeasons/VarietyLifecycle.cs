using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class VarietyLifecycle : BaseEntity
{
    private readonly List<LifecycleStage> _stages = [];
    private readonly List<ProtocolAdoption> _adoptions = [];

    private VarietyLifecycle()
    {
    }

    private VarietyLifecycle(
        Guid id,
        Guid varietyId,
        string protocolCode,
        string protocolName,
        int version,
        DateOnly effectiveDate,
        bool isCurrent,
        ProtocolLifecycleStatus status,
        string standardCode,
        string standardVersion,
        string? technicalReference,
        ProtocolScopeType scopeType,
        Guid? approvedByUserId,
        string? approverFullName,
        string? approverTechnicalTitle,
        string? approverCredentialRef,
        DateTimeOffset? approvedAt,
        string? changeSummary)
        : base(id)
    {
        VarietyId = varietyId;
        ProtocolCode = protocolCode.Trim();
        ProtocolName = protocolName.Trim();
        Version = version;
        EffectiveDate = effectiveDate;
        IsCurrent = isCurrent;
        Status = status;
        StandardCode = standardCode.Trim();
        StandardVersion = standardVersion.Trim();
        TechnicalReference = string.IsNullOrWhiteSpace(technicalReference) ? null : technicalReference.Trim();
        ScopeType = scopeType;
        ApprovedByUserId = approvedByUserId;
        ApproverFullName = string.IsNullOrWhiteSpace(approverFullName) ? null : approverFullName.Trim();
        ApproverTechnicalTitle = string.IsNullOrWhiteSpace(approverTechnicalTitle) ? null : approverTechnicalTitle.Trim();
        ApproverCredentialRef = string.IsNullOrWhiteSpace(approverCredentialRef) ? null : approverCredentialRef.Trim();
        ApprovedAt = approvedAt;
        ChangeSummary = string.IsNullOrWhiteSpace(changeSummary) ? null : changeSummary.Trim();
    }

    public const int MaxProtocolCodeLength = 50;
    public const int MaxProtocolNameLength = 200;
    public const int MaxStandardCodeLength = 50;
    public const int MaxStandardVersionLength = 30;
    public const int MaxTechnicalReferenceLength = 500;
    public const int MaxApproverFullNameLength = 150;
    public const int MaxApproverTechnicalTitleLength = 150;
    public const int MaxApproverCredentialRefLength = 200;
    public const int MaxChangeSummaryLength = 1000;
    public const string DefaultStandardCode = "TCVN 11892-1:2017";
    public const string DefaultStandardVersion = "2017";
    public const string CurrentStandardCode = "TCVN 11892-1:2026";
    public const string CurrentStandardVersion = "2026";

    public Guid VarietyId { get; private set; }

    public string ProtocolCode { get; private set; } = string.Empty;

    public string ProtocolName { get; private set; } = string.Empty;

    public int Version { get; private set; } = 1;

    public DateOnly EffectiveDate { get; private set; }

    public DateOnly? EffectiveTo { get; private set; }

    public DateOnly? ReviewOn { get; private set; }

    public Guid? BaseLifecycleId { get; private set; }

    public bool IsCurrent { get; private set; }

    public ProtocolLifecycleStatus Status { get; private set; } = ProtocolLifecycleStatus.Draft;

    public string StandardCode { get; private set; } = DefaultStandardCode;

    public string StandardVersion { get; private set; } = DefaultStandardVersion;

    public string? TechnicalReference { get; private set; }

    public ProtocolScopeType ScopeType { get; private set; } = ProtocolScopeType.AllVarietyOrchards;

    public Guid? ApprovedByUserId { get; private set; }

    public string? ApproverFullName { get; private set; }

    public string? ApproverTechnicalTitle { get; private set; }

    public string? ApproverCredentialRef { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public string? ChangeSummary { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public Variety? Variety { get; private set; }

    public User? ApprovedByUser { get; private set; }

    public IReadOnlyCollection<LifecycleStage> Stages => _stages.AsReadOnly();

    public IReadOnlyCollection<ProtocolAdoption> Adoptions => _adoptions.AsReadOnly();

    public static Result<VarietyLifecycle> CreateDraft(
        Guid varietyId,
        string protocolCode,
        string protocolName,
        DateOnly effectiveDate,
        string standardCode = DefaultStandardCode,
        string standardVersion = DefaultStandardVersion,
        string? technicalReference = null,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards,
        string? changeSummary = null,
        int version = 1,
        Guid? baseLifecycleId = null)
    {
        var baseValidation = ValidateMetadata(varietyId, protocolCode, protocolName, standardCode, standardVersion);
        if (baseValidation.IsFailure)
        {
            return Result.Failure<VarietyLifecycle>(baseValidation.Error);
        }

        if (version < 1)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.InvalidVersion);
        }

        return Result.Success(new VarietyLifecycle(
            Guid.NewGuid(),
            varietyId,
            protocolCode,
            protocolName,
            version,
            effectiveDate,
            isCurrent: false,
            ProtocolLifecycleStatus.Draft,
            standardCode,
            standardVersion,
            technicalReference,
            scopeType,
            approvedByUserId: null,
            approverFullName: null,
            approverTechnicalTitle: null,
            approverCredentialRef: null,
            approvedAt: null,
            changeSummary)
        {
            BaseLifecycleId = baseLifecycleId
        });
    }

    public static Result<VarietyLifecycle> CreatePublished(
        Guid varietyId,
        string protocolCode,
        string protocolName,
        DateOnly effectiveDate,
        DateOnly todayInVietnam,
        Guid approvedByUserId,
        string approverFullName,
        string approverTechnicalTitle,
        string approverCredentialRef,
        DateTimeOffset approvedAt,
        string standardCode = DefaultStandardCode,
        string standardVersion = DefaultStandardVersion,
        string? technicalReference = null,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards,
        string? changeSummary = null,
        int version = 1)
    {
        var baseValidation = ValidateMetadata(varietyId, protocolCode, protocolName, standardCode, standardVersion);
        if (baseValidation.IsFailure)
        {
            return Result.Failure<VarietyLifecycle>(baseValidation.Error);
        }

        if (version < 1)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.InvalidVersion);
        }

        if (approvedByUserId == Guid.Empty
            || string.IsNullOrWhiteSpace(approverFullName)
            || string.IsNullOrWhiteSpace(approverTechnicalTitle)
            || string.IsNullOrWhiteSpace(approverCredentialRef))
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.ApproverCredentialsRequired);
        }

        var isCurrent = effectiveDate <= todayInVietnam;

        return Result.Success(new VarietyLifecycle(
            Guid.NewGuid(),
            varietyId,
            protocolCode,
            protocolName,
            version,
            effectiveDate,
            isCurrent,
            ProtocolLifecycleStatus.Published,
            standardCode,
            standardVersion,
            technicalReference,
            scopeType,
            approvedByUserId,
            approverFullName,
            approverTechnicalTitle,
            approverCredentialRef,
            approvedAt.ToUniversalTime(),
            changeSummary));
    }

    // Compatibility factory for existing test fixtures creating a Cooperative protocol baseline.
    public static Result<VarietyLifecycle> Create(
        Guid memberOrchardId,
        Guid varietyId,
        DateOnly effectiveDate,
        int version = 1,
        bool isCurrent = true)
    {
        _ = memberOrchardId;
        if (varietyId == Guid.Empty)
        {
            return Result.Failure<VarietyLifecycle>(Error.Validation("VarietyLifecycle.VarietyRequired", "Variety identifier cannot be empty."));
        }

        if (version < 1)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.InvalidVersion);
        }

        var suffix = varietyId.ToString("N")[..8].ToUpperInvariant();
        return Result.Success(new VarietyLifecycle(
            Guid.NewGuid(),
            varietyId,
            $"VG-{suffix}-V{version}",
            "Cooperative VietGAP Protocol",
            version,
            effectiveDate,
            isCurrent,
            ProtocolLifecycleStatus.Published,
            DefaultStandardCode,
            DefaultStandardVersion,
            technicalReference: null,
            ProtocolScopeType.AllVarietyOrchards,
            approvedByUserId: null,
            approverFullName: "Cooperative Technical Board",
            approverTechnicalTitle: "Agronomy Specialist",
            approverCredentialRef: "VG-CERT-DEFAULT",
            approvedAt: null,
            changeSummary: null));
    }

    public Result<LifecycleStage> AddLifecycleStage(
        int stageOrder,
        string stageName,
        string? technicalGuidance = null,
        string? description = null,
        string? vietGapClauseRef = null)
    {
        if (stageOrder <= 0)
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.InvalidStageOrder);
        }

        if (string.IsNullOrWhiteSpace(stageName))
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.StageNameRequired);
        }

        if (_stages.Any(s => s.StageOrder == stageOrder))
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.DuplicateStageOrder);
        }

        var stage = LifecycleStage.Create(
            Id,
            stageOrder,
            stageName,
            technicalGuidance,
            description,
            vietGapClauseRef);

        stage.VarietyLifecycle = this;
        _stages.Add(stage);
        return Result.Success(stage);
    }

    public Result UpdateDraftMetadata(
        string protocolName,
        DateOnly effectiveDate,
        string standardCode,
        string standardVersion,
        string? technicalReference,
        ProtocolScopeType scopeType,
        string? changeSummary)
    {
        if (Status != ProtocolLifecycleStatus.Draft)
        {
            return Result.Failure(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        var validation = ValidateMetadata(VarietyId, ProtocolCode, protocolName, standardCode, standardVersion);
        if (validation.IsFailure)
        {
            return validation;
        }

        ProtocolName = protocolName.Trim();
        EffectiveDate = effectiveDate;
        StandardCode = standardCode.Trim();
        StandardVersion = standardVersion.Trim();
        TechnicalReference = string.IsNullOrWhiteSpace(technicalReference) ? null : technicalReference.Trim();
        ScopeType = scopeType;
        ChangeSummary = string.IsNullOrWhiteSpace(changeSummary) ? null : changeSummary.Trim();
        _stages.Clear();
        return Result.Success();
    }

    public Result PublishDraft(
        DateOnly todayInVietnam,
        Guid approvedByUserId,
        string approverFullName,
        string approverTechnicalTitle,
        string approverCredentialRef,
        DateTimeOffset approvedAt,
        bool orchardScoped = false)
    {
        if (Status != ProtocolLifecycleStatus.Draft)
        {
            return Result.Failure(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        var stageValidation = Validate();
        if (stageValidation.IsFailure)
        {
            return stageValidation;
        }

        if (approvedByUserId == Guid.Empty
            || string.IsNullOrWhiteSpace(approverFullName)
            || string.IsNullOrWhiteSpace(approverTechnicalTitle)
            || string.IsNullOrWhiteSpace(approverCredentialRef))
        {
            return Result.Failure(VarietyLifecycleErrors.ApproverCredentialsRequired);
        }

        Status = ProtocolLifecycleStatus.Published;
        ApprovedByUserId = approvedByUserId;
        ApproverFullName = approverFullName.Trim();
        ApproverTechnicalTitle = approverTechnicalTitle.Trim();
        ApproverCredentialRef = approverCredentialRef.Trim();
        ApprovedAt = approvedAt.ToUniversalTime();
        IsCurrent = !orchardScoped && EffectiveDate <= todayInVietnam;
        return Result.Success();
    }

    public Result SetDraftValidity(DateOnly? effectiveTo, DateOnly? reviewOn)
    {
        if (Status != ProtocolLifecycleStatus.Draft)
        {
            return Result.Failure(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        if (effectiveTo.HasValue && effectiveTo.Value < EffectiveDate)
        {
            return Result.Failure(VarietyLifecycleErrors.InvalidEffectiveRange);
        }

        EffectiveTo = effectiveTo;
        ReviewOn = reviewOn;
        return Result.Success();
    }

    public Result Validate()
    {
        if (_stages.Count == 0)
        {
            return Result.Failure(VarietyLifecycleErrors.StagesRequired);
        }

        if (!_stages.Any(s => s.SeasonalStages.Count > 0))
        {
            return Result.Failure(VarietyLifecycleErrors.SeasonalStagesRequired);
        }

        return Result.Success();
    }

    public Result<VarietyLifecycle> CreateNextPublishedVersion(
        string protocolName,
        DateOnly newEffectiveDate,
        DateOnly todayInVietnam,
        Guid approvedByUserId,
        string approverFullName,
        string approverTechnicalTitle,
        string approverCredentialRef,
        DateTimeOffset approvedAt,
        string changeSummary,
        string standardCode = DefaultStandardCode,
        string standardVersion = DefaultStandardVersion,
        string? technicalReference = null,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards)
    {
        if (Status != ProtocolLifecycleStatus.Published || EffectiveDate > todayInVietnam)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        if (newEffectiveDate < EffectiveDate)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent);
        }

        if (string.IsNullOrWhiteSpace(changeSummary))
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.ChangeSummaryRequired);
        }

        var nextResult = CreatePublished(
            VarietyId,
            ProtocolCode,
            string.IsNullOrWhiteSpace(protocolName) ? ProtocolName : protocolName,
            newEffectiveDate,
            todayInVietnam,
            approvedByUserId,
            approverFullName,
            approverTechnicalTitle,
            approverCredentialRef,
            approvedAt,
            string.IsNullOrWhiteSpace(standardCode) ? StandardCode : standardCode,
            string.IsNullOrWhiteSpace(standardVersion) ? StandardVersion : standardVersion,
            technicalReference ?? TechnicalReference,
            scopeType,
            changeSummary,
            Version + 1);

        if (nextResult.IsFailure)
        {
            return nextResult;
        }

        if (nextResult.Value.IsCurrent)
        {
            Supersede();
        }

        return nextResult;
    }

    public void ActivateScheduledVersion()
    {
        if (Status == ProtocolLifecycleStatus.Published)
        {
            IsCurrent = true;
        }
    }

    public void Supersede()
    {
        IsCurrent = false;
        if (Status == ProtocolLifecycleStatus.Published)
        {
            Status = ProtocolLifecycleStatus.Superseded;
        }

        foreach (var adoption in _adoptions)
        {
            adoption.Supersede();
        }
    }

    public void Retire()
    {
        IsCurrent = false;
        Status = ProtocolLifecycleStatus.Retired;
        foreach (var adoption in _adoptions)
        {
            adoption.Supersede();
        }
    }

    private static Result ValidateMetadata(
        Guid varietyId,
        string protocolCode,
        string protocolName,
        string standardCode,
        string standardVersion)
    {
        if (varietyId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("VarietyLifecycle.VarietyIdRequired", "Variety identifier cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(protocolCode) || protocolCode.Trim().Length > MaxProtocolCodeLength)
        {
            return Result.Failure(Error.Validation("VarietyLifecycle.InvalidProtocolCode", "Protocol code is required and must fit storage limits."));
        }

        if (string.IsNullOrWhiteSpace(protocolName) || protocolName.Trim().Length > MaxProtocolNameLength)
        {
            return Result.Failure(Error.Validation("VarietyLifecycle.InvalidProtocolName", "Protocol name is required and must fit storage limits."));
        }

        if (string.IsNullOrWhiteSpace(standardCode) || standardCode.Trim().Length > MaxStandardCodeLength)
        {
            return Result.Failure(Error.Validation("VarietyLifecycle.InvalidStandardCode", "VietGAP standard code is required and must fit storage limits."));
        }

        if (string.IsNullOrWhiteSpace(standardVersion) || standardVersion.Trim().Length > MaxStandardVersionLength)
        {
            return Result.Failure(Error.Validation("VarietyLifecycle.InvalidStandardVersion", "VietGAP standard version is required and must fit storage limits."));
        }

        return Result.Success();
    }
}
