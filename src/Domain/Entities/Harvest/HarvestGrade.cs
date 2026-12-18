using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class HarvestGrade : BaseEntity
{
    public const int MaxGradeNameLength = 50;
    public const int MaxDescriptionLength = 500;
    public const int MaxGradesPerVariety = 50;

    private HarvestGrade()
    {
    }

    private HarvestGrade(
        Guid id,
        Guid memberOrchardId,
        Guid varietyId,
        string gradeName,
        int gradeOrder,
        string? description)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        VarietyId = varietyId;
        GradeName = gradeName.Trim();
        GradeOrder = gradeOrder;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Status = HarvestGradeStatus.Active;
    }

    public Guid MemberOrchardId { get; private set; }

    public Guid VarietyId { get; private set; }

    public string GradeName { get; private set; } = string.Empty;

    public int GradeOrder { get; private set; }

    public string? Description { get; private set; }

    public HarvestGradeStatus Status { get; private set; } = HarvestGradeStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Variety? Variety { get; private set; }

    public static Result<HarvestGrade> Create(
        Guid memberOrchardId,
        Guid varietyId,
        string gradeName,
        int gradeOrder,
        string? description = null)
    {
        if (memberOrchardId == Guid.Empty)
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.MemberOrchardIdRequired);
        }

        if (varietyId == Guid.Empty)
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.VarietyIdRequired);
        }

        if (string.IsNullOrWhiteSpace(gradeName))
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.GradeNameRequired);
        }

        var trimmedName = gradeName.Trim();
        if (trimmedName.Length > MaxGradeNameLength)
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.GradeNameExceedsLength);
        }

        if (gradeOrder <= 0)
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.InvalidOrder);
        }

        var trimmedDesc = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmedDesc is not null && trimmedDesc.Length > MaxDescriptionLength)
        {
            return Result.Failure<HarvestGrade>(HarvestGradeErrors.DescriptionExceedsLength);
        }

        return Result.Success(new HarvestGrade(
            Guid.NewGuid(),
            memberOrchardId,
            varietyId,
            trimmedName,
            gradeOrder,
            trimmedDesc));
    }

    public Result Update(string gradeName, int gradeOrder, string? description)
    {
        if (string.IsNullOrWhiteSpace(gradeName))
        {
            return Result.Failure(HarvestGradeErrors.GradeNameRequired);
        }

        var trimmedName = gradeName.Trim();
        if (trimmedName.Length > MaxGradeNameLength)
        {
            return Result.Failure(HarvestGradeErrors.GradeNameExceedsLength);
        }

        if (gradeOrder <= 0)
        {
            return Result.Failure(HarvestGradeErrors.InvalidOrder);
        }

        var trimmedDesc = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmedDesc is not null && trimmedDesc.Length > MaxDescriptionLength)
        {
            return Result.Failure(HarvestGradeErrors.DescriptionExceedsLength);
        }

        GradeName = trimmedName;
        GradeOrder = gradeOrder;
        Description = trimmedDesc;

        return Result.Success();
    }

    public Result Retire()
    {
        if (Status == HarvestGradeStatus.Retired)
        {
            return Result.Failure(HarvestGradeErrors.AlreadyRetired);
        }

        Status = HarvestGradeStatus.Retired;
        return Result.Success();
    }

    public Result Activate()
    {
        if (Status == HarvestGradeStatus.Retired)
        {
            return Result.Failure(HarvestGradeErrors.InvalidStatusTransition);
        }

        Status = HarvestGradeStatus.Active;
        return Result.Success();
    }
}
