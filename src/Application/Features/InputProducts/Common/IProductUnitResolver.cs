namespace HQSCare.Application.Features.InputProducts.Common;

public interface IProductUnitResolver
{
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ProductUnitChoice>>> LoadAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken ct);
}
