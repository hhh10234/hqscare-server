namespace HQSCare.Application.Common.Logging;

public static class IdentifierMasker
{
    public static string Mask(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return "***";
        }

        var trimmed = identifier.Trim();
        var lastAtIndex = trimmed.LastIndexOf('@');
        if (lastAtIndex >= 0)
        {
            return EmailMasker.Mask(trimmed);
        }

        var keepCount = Math.Min(3, trimmed.Length / 2);
        if (keepCount == 0)
        {
            return "***";
        }

        var visiblePrefix = trimmed[..keepCount];
        return $"{visiblePrefix}***";
    }
}
