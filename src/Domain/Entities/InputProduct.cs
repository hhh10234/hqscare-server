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
        string? activeIngredient)
        : base(id)
    {
        ProductName = productName.Trim();
        Category = category.Trim();
        PurchasePackage = purchasePackage.Trim();
        Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        Manufacturer = string.IsNullOrWhiteSpace(manufacturer) ? null : manufacturer.Trim();
        ActiveIngredient = string.IsNullOrWhiteSpace(activeIngredient) ? null : activeIngredient.Trim();
        Status = MasterDataStatus.Active;
    }

    public const int MaxProductNameLength = 150;
    public const int MaxCategoryLength = 50;
    public const int MaxPurchasePackageLength = 100;
    public const int MaxBrandLength = 100;
    public const int MaxManufacturerLength = 150;
    public const int MaxActiveIngredientLength = 250;

    public string ProductName { get; private set; } = string.Empty;

    public string Category { get; private set; } = string.Empty;

    public string PurchasePackage { get; private set; } = string.Empty;

    public string? Brand { get; private set; }

    public string? Manufacturer { get; private set; }

    public string? ActiveIngredient { get; private set; }

    public MasterDataStatus Status { get; private set; } = MasterDataStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public static InputProduct Create(
        string productName,
        string category,
        string purchasePackage,
        string? brand = null,
        string? manufacturer = null,
        string? activeIngredient = null)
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

        return new InputProduct(
            Guid.NewGuid(),
            productName,
            category,
            purchasePackage,
            brand,
            manufacturer,
            activeIngredient);
    }

    public void Update(
        string productName,
        string category,
        string purchasePackage,
        string? brand,
        string? manufacturer,
        string? activeIngredient)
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

        ProductName = productName.Trim();
        Category = category.Trim();
        PurchasePackage = purchasePackage.Trim();
        Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        Manufacturer = string.IsNullOrWhiteSpace(manufacturer) ? null : manufacturer.Trim();
        ActiveIngredient = string.IsNullOrWhiteSpace(activeIngredient) ? null : activeIngredient.Trim();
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
}
