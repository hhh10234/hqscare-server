namespace HQSCare.Application.Common.Logging;

public static class EmailMasker
{
    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "***";
        }

        var lastAtIndex = email.LastIndexOf('@');
        if (lastAtIndex < 0)
        {
            return "***";
        }

        var localPart = email[..lastAtIndex];
        var domainPart = email[(lastAtIndex + 1)..];

        var keepCount = Math.Min(3, localPart.Length / 2);
        var visiblePrefix = localPart[..keepCount];

        return $"{visiblePrefix}***@{domainPart}";
    }
}
