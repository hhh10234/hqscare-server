using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class CareAction : BaseEntity
{
    private CareAction()
    {
    }

    private CareAction(
        Guid id,
        Guid seasonalStageId,
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions,
        Guid? defaultInputProductId,
        decimal? defaultQuantity,
        CareEnforcementLevel enforcementLevel,
        string? vietGapCriterionCode,
        int allowedToleranceDays,
        string? recommendedDosage,
        int? preHarvestCutoffDays)
        : base(id)
    {
        SeasonalStageId = seasonalStageId;
        CareType = careType.Trim();
        Recurrence = recurrence;
        CycleIntervalDays = cycleIntervalDays;
        Milestone = string.IsNullOrWhiteSpace(milestone) ? null : milestone.Trim();
        Instructions = string.IsNullOrWhiteSpace(instructions) ? null : instructions.Trim();
        DefaultInputProductId = defaultInputProductId;
        DefaultQuantity = defaultQuantity;
        EnforcementLevel = enforcementLevel;
        VietGapCriterionCode = string.IsNullOrWhiteSpace(vietGapCriterionCode) ? null : vietGapCriterionCode.Trim();
        AllowedToleranceDays = allowedToleranceDays;
        RecommendedDosage = string.IsNullOrWhiteSpace(recommendedDosage) ? null : recommendedDosage.Trim();
        PreHarvestCutoffDays = preHarvestCutoffDays;
    }

    public const int MaxCareTypeLength = 100;
    public const int MaxMilestoneLength = 150;
    public const int MaxVietGapCriterionCodeLength = 100;
    public const int MaxRecommendedDosageLength = 200;
    public const int DefaultAllowedToleranceDays = 3;

    public Guid SeasonalStageId { get; private set; }

    public string CareType { get; private set; } = string.Empty;

    public CareActionRecurrence Recurrence { get; private set; }

    public int? CycleIntervalDays { get; private set; }

    public string? Milestone { get; private set; }

    public string? Instructions { get; private set; }

    public Guid? DefaultInputProductId { get; private set; }

    public decimal? DefaultQuantity { get; private set; }

    public CareEnforcementLevel EnforcementLevel { get; private set; } = CareEnforcementLevel.Mandatory;

    public string? VietGapCriterionCode { get; private set; }

    public int AllowedToleranceDays { get; private set; } = DefaultAllowedToleranceDays;

    public string? RecommendedDosage { get; private set; }

    public int? PreHarvestCutoffDays { get; private set; }

    public string? ProtocolProductBasis { get; private set; }

    public int? ProtocolProductPhiDays { get; private set; }

    public string? ProtocolProductRegistrationCode { get; private set; }

    public void PinProductBasis(InputProduct product)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (DefaultInputProductId != product.Id || ProtocolProductBasis is not null)
        {
            throw new InvalidOperationException("A protocol product basis can only be pinned once for its specified product.");
        }

        ProtocolProductPhiDays = product.PreHarvestIntervalDays;
        ProtocolProductRegistrationCode = product.RegistrationCode;
        ProtocolProductBasis = System.Text.Json.JsonSerializer.Serialize(new
        {
            inputProductId = product.Id,
            productName = product.ProductName,
            registrationCode = product.RegistrationCode,
            catalogRowVersion = Convert.ToBase64String(product.RowVersion),
            preHarvestIntervalDays = product.PreHarvestIntervalDays,
            reEntryIntervalHours = product.ReEntryIntervalHours,
            permittedStatus = product.VietGapPermittedStatus.ToString(),
            defaultQuantity = DefaultQuantity,
            recommendedDosage = RecommendedDosage,
            preHarvestCutoffDays = PreHarvestCutoffDays
        });
    }

    public SeasonalStage? SeasonalStage { get; internal set; }

    public InputProduct? DefaultInputProduct { get; internal set; }

    internal static CareAction Create(
        Guid seasonalStageId,
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions,
        Guid? defaultInputProductId,
        decimal? defaultQuantity,
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Mandatory,
        string? vietGapCriterionCode = null,
        int allowedToleranceDays = DefaultAllowedToleranceDays,
        string? recommendedDosage = null,
        int? preHarvestCutoffDays = null)
    {
        return new CareAction(
            Guid.NewGuid(),
            seasonalStageId,
            careType,
            recurrence,
            cycleIntervalDays,
            milestone,
            instructions,
            defaultInputProductId,
            defaultQuantity,
            enforcementLevel,
            vietGapCriterionCode,
            allowedToleranceDays,
            recommendedDosage,
            preHarvestCutoffDays);
    }
}
