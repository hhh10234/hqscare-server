using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputProductRepository(ApplicationDbContext context) : IInputProductRepository
{
    public async Task<InputProduct?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputProducts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<InputProduct?> GetTrackedByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputProducts.FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<InputProduct?> GetByNameAndManufacturerAsync(
        string productName, string? manufacturer, Guid? excludedId = null, CancellationToken ct = default)
    {
        // EF translates "== manufacturer" with C# null semantics (IS NULL when null), matching the unfiltered unique
        // index UQ_InputProducts_Name_Manufacturer, where two NULL manufacturers collide.
        return await context.InputProducts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProductName == productName && p.Manufacturer == manufacturer
                && (!excludedId.HasValue || p.Id != excludedId.Value), ct);
    }

    public async Task<InputProduct?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var product = await context.InputProducts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is not null)
        {
            context.Entry(product).Property(p => p.RowVersion).OriginalValue = originalRowVersion;
        }

        return product;
    }

    public async Task<bool> IsInUseAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CampaignItems.AnyAsync(c => c.InputProductId == id, ct)
            || await context.InventoryItems.AnyAsync(i => i.InputProductId == id, ct);
    }

    public async Task AddAsync(InputProduct inputProduct, CancellationToken ct = default)
    {
        await context.InputProducts.AddAsync(inputProduct, ct);
    }

    public void Remove(InputProduct inputProduct)
    {
        context.InputProducts.Remove(inputProduct);
    }
}
