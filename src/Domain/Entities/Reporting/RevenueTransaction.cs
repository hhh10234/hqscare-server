using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class RevenueTransaction : BaseEntity
{
    public const int MaxReferenceLength = 100;
    public const int MaxNoteLength = 500;
    public const decimal MaxAllowedAmount = 9_999_999_999_999_999.99m;

    private RevenueTransaction()
    {
    }

    private RevenueTransaction(
        Guid id,
        Guid cropSeasonId,
        Guid zoneId,
        RevenueSource source,
        decimal? quantity,
        Guid? harvestGradeId,
        decimal? unitPrice,
        decimal amount,
        DateOnly transactionDate,
        string? reference,
        string? note)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        ZoneId = zoneId;
        Source = source;
        Quantity = quantity;
        HarvestGradeId = harvestGradeId;
        UnitPrice = unitPrice;
        Amount = amount;
        TransactionDate = transactionDate;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid CropSeasonId { get; private set; }

    public Guid ZoneId { get; private set; }

    public RevenueSource Source { get; private set; }

    public decimal? Quantity { get; private set; }

    public Guid? HarvestGradeId { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly TransactionDate { get; private set; }

    public string? Reference { get; private set; }

    public string? Note { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public CropSeason? CropSeason { get; private set; }

    public Zone? Zone { get; private set; }

    public HarvestGrade? HarvestGrade { get; private set; }

    // FE-02 AMENDMENT-v0.9 D8, D9 (GBR-152): recorded by the system when a member settlement is paid. Goods the buyer returned after
    // payment lower the revenue, so only this source may hold a negative amount.
    public static RevenueTransaction FromSettlement(CropSeason cropSeason, decimal amount, DateOnly paymentDate, string statementNumber)
    {
        ArgumentNullException.ThrowIfNull(cropSeason);
        ArgumentException.ThrowIfNullOrWhiteSpace(statementNumber);
        ArgumentOutOfRangeException.ThrowIfZero(amount);
        return new RevenueTransaction(Guid.NewGuid(), cropSeason.Id, cropSeason.ZoneId, RevenueSource.CooperativeContract, null, null, null,
            amount, paymentDate, statementNumber, null);
    }

    public static Result<RevenueTransaction> Create(
        Guid cropSeasonId,
        Guid zoneId,
        RevenueSource source,
        decimal amount,
        DateOnly transactionDate,
        CropSeason cropSeason,
        decimal? quantity = null,
        Guid? harvestGradeId = null,
        decimal? unitPrice = null,
        string? reference = null,
        string? note = null,
        HarvestGrade? harvestGrade = null)
    {
        if (cropSeason is null)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.CropSeasonRequired);
        }

        if (cropSeasonId == Guid.Empty)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.CropSeasonIdRequired);
        }

        if (cropSeason.Id != cropSeasonId)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.CropSeasonIdMismatch);
        }

        if (zoneId == Guid.Empty)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.ZoneIdRequired);
        }

        if (cropSeason.ZoneId != zoneId)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.ZoneMismatchCropSeason);
        }

        if (!Enum.IsDefined(source))
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.InvalidRevenueSource);
        }

        if (amount <= 0m)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.AmountMustBeGreaterThanZero);
        }

        if (amount != decimal.Round(amount, 2))
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.AmountScaleExceeded);
        }

        if (amount > MaxAllowedAmount)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.AmountExceedsAllowedRange);
        }

        if (transactionDate == default)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.TransactionDateRequired);
        }

        if (quantity.HasValue)
        {
            if (quantity.Value <= 0m)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.QuantityMustBePositive);
            }

            if (!HarvestMassUnit.HasValidScale(quantity.Value, 4))
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.QuantityScaleExceeded);
            }

            if (quantity.Value > HarvestMassUnit.MaxAllowedQuantity)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.QuantityExceedsAllowedRange);
            }
        }

        if (unitPrice.HasValue)
        {
            if (unitPrice.Value <= 0m)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.UnitPriceMustBePositive);
            }

            if (unitPrice.Value != decimal.Round(unitPrice.Value, 2))
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.UnitPriceScaleExceeded);
            }

            if (unitPrice.Value > MaxAllowedAmount)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.UnitPriceExceedsAllowedRange);
            }
        }

        if (harvestGradeId.HasValue && harvestGradeId.Value != Guid.Empty)
        {
            if (harvestGrade is null)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.HarvestGradeRequired);
            }

            if (harvestGrade.Id != harvestGradeId.Value)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.HarvestGradeIdMismatch);
            }

            if (harvestGrade.Status != HarvestGradeStatus.Active)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.GradeRetiredOrNotFound);
            }

            if (cropSeason.Zone is null)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.ZoneContextRequired);
            }

            if (cropSeason.Zone.Id != zoneId)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.ZoneMismatchCropSeason);
            }

            if (harvestGrade.MemberOrchardId != cropSeason.Zone.MemberOrchardId)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.GradeRetiredOrNotFound);
            }

            if (harvestGrade.VarietyId != cropSeason.VarietyId)
            {
                return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.GradeRetiredOrNotFound);
            }
        }

        var trimmedReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (trimmedReference is not null && trimmedReference.Length > MaxReferenceLength)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.ReferenceExceedsLength);
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is not null && trimmedNote.Length > MaxNoteLength)
        {
            return Result.Failure<RevenueTransaction>(RevenueTransactionErrors.NoteExceedsLength);
        }

        return Result.Success(new RevenueTransaction(
            Guid.NewGuid(),
            cropSeasonId,
            zoneId,
            source,
            quantity,
            harvestGradeId,
            unitPrice,
            amount,
            transactionDate,
            trimmedReference,
            trimmedNote));
    }
}
