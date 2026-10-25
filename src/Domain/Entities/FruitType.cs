using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class FruitType : BaseEntity
{
    private FruitType()
    {
    }

    private FruitType(
        Guid id,
        string code,
        string name,
        string? description)
        : base(id)
    {
        Code = NormalizeCode(code);
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Status = MasterDataStatus.Active;
    }

    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 150;
    public const int MaxDescriptionLength = 500;

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public MasterDataStatus Status { get; private set; } = MasterDataStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<Variety> Varieties => _varieties.AsReadOnly();
    private readonly List<Variety> _varieties = [];

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    public static FruitType Create(string code, string name, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (code.Trim().Length > MaxCodeLength)
        {
            throw new ArgumentException($"Fruit type code cannot exceed {MaxCodeLength} characters.", nameof(code));
        }

        if (name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException($"Fruit type name cannot exceed {MaxNameLength} characters.", nameof(name));
        }

        if (description != null && description.Trim().Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description cannot exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        return new FruitType(Guid.NewGuid(), code, name, description);
    }

    public void Update(string name, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException($"Fruit type name cannot exceed {MaxNameLength} characters.", nameof(name));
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
            return Result.Failure(FruitTypeErrors.AlreadyInactive);
        }

        Status = MasterDataStatus.Inactive;
        return Result.Success();
    }

    public Result Activate()
    {
        if (Status == MasterDataStatus.Active)
        {
            return Result.Failure(FruitTypeErrors.AlreadyActive);
        }

        Status = MasterDataStatus.Active;
        return Result.Success();
    }
}
