#if !NAME_KEY_DROP
namespace HQSCare.Application.Common.Helpers;

public static class LegacyCatalogCode
{
    public const int MaxLength = 50;

    public static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
#endif
