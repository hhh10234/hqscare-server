using System.Text;
using System.Text.RegularExpressions;

namespace HQSCare.Domain.Common;

public static partial class BusinessNameNormalizer
{
    public static string Normalize(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Length == 0)
        {
            return string.Empty;
        }

        var trimmed = input.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var normalized = trimmed.Normalize(NormalizationForm.FormC);
        var collapsed = WhitespaceRegex().Replace(normalized, " ");
        // Lowercasing can make a previously uncomposable sequence eligible for NFC composition.
        return collapsed.ToLowerInvariant().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
