using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class Variety : BaseEntity
{
    private Variety()
    {
    }

    private Variety(
        Guid id,
        Guid fruitTypeId,
        string code,
        string name,
        string? description)
        : base(id)
    {
        FruitTypeId = fruitTypeId;
        Code = NormalizeCode(code);
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Status = MasterDataStatus.Active;
    }

    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 150;
    public const int MaxDescriptionLength = 500;

    public Guid FruitTypeId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public MasterDataStatus Status { get; private set; } = MasterDataStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public FruitType? FruitType { get; private set; }

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    public static Variety Create(Guid fruitTypeId, string code, string name, string? description = null)
    {
        if (fruitTypeId == Guid.Empty)
        {
            throw new ArgumentException("Fruit type identifier cannot be empty Guid.", nameof(fruitTypeId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (code.Trim().Length > MaxCodeLength)
        {
            throw new ArgumentException($"Variety code cannot exceed {MaxCodeLength} characters.", nameof(code));
        }

        if (name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException($"Variety name cannot exceed {MaxNameLength} characters.", nameof(name));
        }

        if (description != null && description.Trim().Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description cannot exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        return new Variety(Guid.NewGuid(), fruitTypeId, code, name, description);
    }

    public void Update(string name, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException($"Variety name cannot exceed {MaxNameLength} characters.", nameof(name));
        }

        if (description != null && description.Trim().Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description cannot exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public Result Retire()
    {
        if (Status == MasterDataStatus.Inactive)
        {
            return Result.Failure(VarietyErrors.AlreadyInactive);
        }

        Status = MasterDataStatus.Inactive;
        return Result.Success();
    }

    public Result Activate()
    {
        if (Status == MasterDataStatus.Active)
        {
            return Result.Failure(VarietyErrors.AlreadyActive);
        }

        Status = MasterDataStatus.Active;
        return Result.Success();
    }
}
