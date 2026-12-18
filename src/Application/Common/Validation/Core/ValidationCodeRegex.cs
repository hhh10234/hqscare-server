using System.Text.RegularExpressions;

namespace HQSCare.Application.Common.Validation;

internal static partial class ValidationCodeRegex
{
    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$")]
    public static partial Regex ThreeSegments();
}
