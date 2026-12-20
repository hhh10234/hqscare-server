using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class HarvestGradeQuantity : BaseEntity
{
    private HarvestGradeQuantity()
    {
    }

    internal HarvestGradeQuantity(
        Guid id,
        Guid harvestRecordId,
        Guid harvestGradeId,
        decimal quantity)
        : base(id)
    {
        HarvestRecordId = harvestRecordId;
        HarvestGradeId = harvestGradeId;
        Quantity = quantity;
    }

    public Guid HarvestRecordId { get; private set; }

    public Guid HarvestGradeId { get; private set; }

    public decimal Quantity { get; private set; }

    public HarvestRecord? HarvestRecord { get; private set; }

    public HarvestGrade? HarvestGrade { get; private set; }

    public static Result<HarvestGradeQuantity> Create(
        Guid harvestRecordId,
        Guid harvestGradeId,
        decimal quantity)
    {
        if (harvestRecordId == Guid.Empty)
        {
            return Result.Failure<HarvestGradeQuantity>(HarvestGradeQuantityErrors.HarvestRecordIdRequired);
        }

        if (harvestGradeId == Guid.Empty)
        {
            return Result.Failure<HarvestGradeQuantity>(HarvestGradeQuantityErrors.HarvestGradeIdRequired);
        }

        if (quantity <= 0m)
        {
            return Result.Failure<HarvestGradeQuantity>(HarvestRecordErrors.GradeQuantityMustBePositive);
        }

        if (!HarvestMassUnit.HasValidScale(quantity, 4))
        {
            return Result.Failure<HarvestGradeQuantity>(HarvestRecordErrors.GradeQuantityScaleExceeded);
        }

        if (quantity > HarvestMassUnit.MaxAllowedQuantity)
        {
            return Result.Failure<HarvestGradeQuantity>(HarvestRecordErrors.GradeQuantityExceedsAllowedRange);
        }

        return Result.Success(new HarvestGradeQuantity(
            Guid.NewGuid(),
            harvestRecordId,
            harvestGradeId,
            quantity));
    }

    internal Result UpdateQuantity(decimal quantity)
    {
        if (quantity <= 0m)
        {
            return Result.Failure(HarvestRecordErrors.GradeQuantityMustBePositive);
        }

        if (!HarvestMassUnit.HasValidScale(quantity, 4))
        {
            return Result.Failure(HarvestRecordErrors.GradeQuantityScaleExceeded);
        }

        if (quantity > HarvestMassUnit.MaxAllowedQuantity)
        {
            return Result.Failure(HarvestRecordErrors.GradeQuantityExceedsAllowedRange);
        }

        Quantity = quantity;
        return Result.Success();
    }
}
