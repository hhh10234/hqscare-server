using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Application.Features.CropCatalog;
using Microsoft.AspNetCore.DataProtection;

namespace HQSCare.Infrastructure.Security;

internal sealed class CropCatalogCursor(IDataProtectionProvider provider, TimeProvider timeProvider) : ICropCatalogCursor
{
    private static readonly TimeSpan CursorLifetime = TimeSpan.FromHours(24);
    private readonly IDataProtector _protector = provider.CreateProtector("HQSCare.CropCatalog.Varieties:v1");

    public string Encode(Guid fruitTypeId, CropCatalogFilter filter, CropCatalogPosition position) =>
        _protector.Protect(JsonSerializer.Serialize(
            new CursorState(fruitTypeId, filter, position, timeProvider.GetUtcNow() + CursorLifetime)));

    public CropCatalogPosition? Decode(string token, Guid fruitTypeId, CropCatalogFilter filter)
    {
        try
        {
            var state = JsonSerializer.Deserialize<CursorState>(_protector.Unprotect(token));
            return state is not null && state.FruitTypeId == fruitTypeId && state.Filter == filter
                && state.ExpiresAt > timeProvider.GetUtcNow() ? state.Position : null;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }

    private sealed record CursorState(
        Guid FruitTypeId, CropCatalogFilter Filter, CropCatalogPosition Position, DateTimeOffset ExpiresAt);
}
