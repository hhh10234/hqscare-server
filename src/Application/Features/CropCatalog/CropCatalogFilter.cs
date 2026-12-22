using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropCatalog;

public sealed record CropCatalogFilter(string? SearchTerm, MasterDataStatus? Status, CropCatalogFilterScope? Scope)
{
    internal static CropCatalogFilter Create(string? term, MasterDataStatus? status, CropCatalogFilterScope? scope) =>
        new(string.IsNullOrWhiteSpace(term) ? null : term.Trim(), status, scope);
}
