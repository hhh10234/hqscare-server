using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputProducts.Common;

public interface IProductUnitCatalog
{
    Task<Result> SetForUnitAsync(Guid unitId, IReadOnlyList<ProductUnitChoice> links, CancellationToken ct);
    Task<Result> SetForProductAsync(Guid productId, IReadOnlyList<ProductUnitChoice> links, CancellationToken ct);
    Task<Result> CheckUnitDeactivationAsync(Guid unitId, CancellationToken ct);
    Task<Result> CheckProductDeactivationAsync(Guid productId, CancellationToken ct);
}
