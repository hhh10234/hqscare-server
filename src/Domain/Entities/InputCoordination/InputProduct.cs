using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class InputProduct : BaseEntity
{
    private InputProduct()
    {
    }

    private InputProduct(
        Guid id,
        string productName,
        string category,
        string purchasePackage,
        string? brand,
        string? manufacturer,
        string? activeIngredient,
        string? registrationCode,
        VietGapPermittedStatus vietGapPermittedStatus,
        int preHarvestIntervalDays,
        int reEntryIntervalHours,
        string? usageRestrictionNote)
        : base(id)
    {
        ProductName = productName.Trim();
        Category = NormalizeCategory(category);
        PurchasePackage = purchasePackage.Trim();
        Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        Manufacturer = string.IsNullOrWhiteSpace(manufacturer) ? null : manufacturer.Trim();
        ActiveIngredient = string.IsNullOrWhiteSpace(activeIngredient) ? null : activeIngredient.Trim();
        RegistrationCode = string.IsNullOrWhiteSpace(registrationCode) ? null : registrationCode.Trim();
        VietGapPermittedStatus = vietGapPermittedStatus;
        PreHarvestIntervalDays = preHarvestIntervalDays;
        ReEntryIntervalHours = reEntryIntervalHours;
        UsageRestrictionNote = string.IsNullOrWhiteSpace(usageRestrictionNote) ? null : usageRestrictionNote.Trim();
        Status = MasterDataStatus.Active;
    }

    public const int MaxProductNameLength = 150;
    public const int MaxCategoryLength = 50;

    public static string NormalizeCategory(string category) =>
        string.Join(' ', category.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public const int MaxPurchasePackageLength = 100;
    public const int MaxBrandLength = 100;
    public const int MaxManufacturerLength = 150;
    public const int MaxActiveIngredientLength = 250;
    public const int MaxRegistrationCodeLength = 100;
    public const int MaxUsageRestrictionNoteLength = 500;

    public string ProductName { get; private set; } = string.Empty;

    public string Category { get; private set; } = string.Empty;

    public string PurchasePackage { get; private set; } = string.Empty;

    public string? Brand { get; private set; }

    public string? Manufacturer { get; private set; }

    public string? ActiveIngredient { get; private set; }

    public string? RegistrationCode { get; private set; }

    public VietGapPermittedStatus VietGapPermittedStatus { get; private set; } = VietGapPermittedStatus.Permitted;

    public int PreHarvestIntervalDays { get; private set; }

    public int ReEntryIntervalHours { get; private set; }

    public string? UsageRestrictionNote { get; private set; }

    public MasterDataStatus Status { get; private set; } = MasterDataStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    private readonly List<InputProductUnit> _unitLinks = [];
    public IReadOnlyCollection<InputProductUnit> UnitLinks => _unitLinks.AsReadOnly();

    public static InputProduct Create(
        string productName,
        string category,
        string purchasePackage,
        string? brand = null,
        string? manufacturer = null,
        string? activeIngredient = null,
        string? registrationCode = null,
        VietGapPermittedStatus vietGapPermittedStatus = VietGapPermittedStatus.Permitted,
        int preHarvestIntervalDays = 0,
        int reEntryIntervalHours = 0,
        string? usageRestrictionNote = null)
    {
        ValidateFields(
            productName,
            category,
            purchasePackage,
            brand,
            manufacturer,
            activeIngredient,
            registrationCode,
            vietGapPermittedStatus,
            preHarvestIntervalDays,
            reEntryIntervalHours,
            usageRestrictionNote);

        return new InputProduct(
            Guid.NewGuid(),
            productName,
            category,
            purchasePackage,
            brand,
            manufacturer,
            activeIngredient,
            registrationCode,
            vietGapPermittedStatus,
            preHarvestIntervalDays,
            reEntryIntervalHours,
            usageRestrictionNote);
    }

    public void Update(
        string productName,
        string category,
        string purchasePackage,
        string? brand,
        string? manufacturer,
        string? activeIngredient,
        string? registrationCode = null,
        VietGapPermittedStatus vietGapPermittedStatus = VietGapPermittedStatus.Permitted,
        int preHarvestIntervalDays = 0,
        int reEntryIntervalHours = 0,
        string? usageRestrictionNote = null)
    {
        ValidateFields(
            productName,
            category,
            purchasePackage,
            brand,
            manufacturer,
            activeIngredient,
            registrationCode,
            vietGapPermittedStatus,
            preHarvestIntervalDays,
            reEntryIntervalHours,
            usageRestrictionNote);

        ProductName = productName.Trim();
        Category = NormalizeCategory(category);
        PurchasePackage = purchasePackage.Trim();
        Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        Manufacturer = string.IsNullOrWhiteSpace(manufacturer) ? null : manufacturer.Trim();
        ActiveIngredient = string.IsNullOrWhiteSpace(activeIngredient) ? null : activeIngredient.Trim();
        RegistrationCode = string.IsNullOrWhiteSpace(registrationCode) ? null : registrationCode.Trim();
        VietGapPermittedStatus = vietGapPermittedStatus;
        PreHarvestIntervalDays = preHarvestIntervalDays;
        ReEntryIntervalHours = reEntryIntervalHours;
        UsageRestrictionNote = string.IsNullOrWhiteSpace(usageRestrictionNote) ? null : usageRestrictionNote.Trim();
    }

    public Result Retire()
    {
        if (Status == MasterDataStatus.Inactive)
        {
            return Result.Failure(InputProductErrors.AlreadyInactive);
        }

        Status = MasterDataStatus.Inactive;
        return Result.Success();
    }

    public Result Activate()
    {
        if (Status == MasterDataStatus.Active)
        {
            return Result.Failure(InputProductErrors.AlreadyActive);
        }

        Status = MasterDataStatus.Active;
        return Result.Success();
    }

    private static void ValidateFields(
        string productName,
        string category,
        string purchasePackage,
        string? brand,
        string? manufacturer,
        string? activeIngredient,
        string? registrationCode,
        VietGapPermittedStatus vietGapPermittedStatus,
        int preHarvestIntervalDays,
        int reEntryIntervalHours,
        string? usageRestrictionNote)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentException.ThrowIfNullOrWhiteSpace(purchasePackage);

        if (productName.Trim().Length > MaxProductNameLength)
        {
            throw new ArgumentException($"Product name cannot exceed {MaxProductNameLength} characters.", nameof(productName));
        }

        if (category.Trim().Length > MaxCategoryLength)
        {
            throw new ArgumentException($"Category cannot exceed {MaxCategoryLength} characters.", nameof(category));
        }

        if (purchasePackage.Trim().Length > MaxPurchasePackageLength)
        {
            throw new ArgumentException($"Purchase package cannot exceed {MaxPurchasePackageLength} characters.", nameof(purchasePackage));
        }

        if (brand != null && brand.Trim().Length > MaxBrandLength)
        {
            throw new ArgumentException($"Brand cannot exceed {MaxBrandLength} characters.", nameof(brand));
        }

        if (manufacturer != null && manufacturer.Trim().Length > MaxManufacturerLength)
        {
            throw new ArgumentException($"Manufacturer cannot exceed {MaxManufacturerLength} characters.", nameof(manufacturer));
        }

        if (activeIngredient != null && activeIngredient.Trim().Length > MaxActiveIngredientLength)
        {
            throw new ArgumentException($"Active ingredient cannot exceed {MaxActiveIngredientLength} characters.", nameof(activeIngredient));
        }

        if (registrationCode != null && registrationCode.Trim().Length > MaxRegistrationCodeLength)
        {
            throw new ArgumentException($"Registration code cannot exceed {MaxRegistrationCodeLength} characters.", nameof(registrationCode));
        }

        if (!Enum.IsDefined(vietGapPermittedStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(vietGapPermittedStatus), "Invalid VietGAP permitted status.");
        }

        if (preHarvestIntervalDays < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(preHarvestIntervalDays), "Pre-harvest interval days cannot be negative.");
        }

        if (reEntryIntervalHours < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(reEntryIntervalHours), "Re-entry interval hours cannot be negative.");
        }

        if (usageRestrictionNote != null && usageRestrictionNote.Trim().Length > MaxUsageRestrictionNoteLength)
        {
            throw new ArgumentException($"Usage restriction note cannot exceed {MaxUsageRestrictionNoteLength} characters.", nameof(usageRestrictionNote));
        }
    }
}
