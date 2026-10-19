namespace HQSCare.Application.Common.Validation;

public static class PropertyPathNormalizer
{
    public static string Normalize(string? propertyPath)
    {
        if (string.IsNullOrWhiteSpace(propertyPath))
        {
            return string.Empty;
        }

        var path = propertyPath.Trim();
        if (path == "$")
        {
            return string.Empty;
        }

        if (path.StartsWith("$.", StringComparison.Ordinal))
        {
            path = path[2..];
        }
        else if (path.StartsWith("$[", StringComparison.Ordinal))
        {
            path = path[1..];
        }
        else if (path.StartsWith('$'))
        {
            path = path[1..];
        }

        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        var parts = path.Split('.');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0)
            {
                continue;
            }

            var bracketIndex = part.IndexOf('[');
            if (bracketIndex > 0)
            {
                var name = part[..bracketIndex];
                var indexer = part[bracketIndex..];
                parts[i] = char.ToLowerInvariant(name[0]) + name[1..] + indexer;
            }
            else if (bracketIndex == 0)
            {
                parts[i] = part;
            }
            else
            {
                parts[i] = char.ToLowerInvariant(part[0]) + part[1..];
            }
        }

        return string.Join('.', parts);
    }
}
