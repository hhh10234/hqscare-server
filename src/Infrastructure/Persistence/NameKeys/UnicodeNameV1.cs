using System.Runtime.InteropServices;
using System.Text;

namespace HQSCare.Infrastructure.Persistence.NameKeys;

internal static class UnicodeNameV1
{
    private const int HangulStart = 0xAC00;
    private const int LeadingStart = 0x1100;
    private const int VowelStart = 0x1161;
    private const int TrailingStart = 0x11A7;
    private const int LeadingCount = 19;
    private const int VowelCount = 21;
    private const int TrailingCount = 28;
    private const int SyllablesPerLeading = VowelCount * TrailingCount;
    private const int SyllableCount = LeadingCount * SyllablesPerLeading;

    internal static string Canonicalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var input = Decode(name);
        var start = 0;
        var end = input.Count;
        while (start < end && IsWhitespace(input[start])) { start++; }
        while (end > start && IsWhitespace(input[end - 1])) { end--; }
        if (start == end) { return string.Empty; }

        var normalized = NormalizeNfc(CollectionsMarshal.AsSpan(input)[start..end]);
        var count = 0;
        var previousWasWhitespace = false;
        foreach (var scalar in CollectionsMarshal.AsSpan(normalized))
        {
            var whitespace = IsWhitespace(scalar);
            if (!whitespace || !previousWasWhitespace)
            {
                normalized[count++] = whitespace ? ' ' : Lookup(UnicodeV1Tables.Lowercase, scalar, scalar);
            }
            previousWasWhitespace = whitespace;
        }

        return ToText(NormalizeNfc(CollectionsMarshal.AsSpan(normalized)[..count]));
    }

    // Kept separate from name transformations so UAX #15 conformance can be checked against its own oracle.
    internal static string NormalizeNfc(string value) => ToText(NormalizeNfc(CollectionsMarshal.AsSpan(Decode(value))));

    private static List<int> Decode(string value)
    {
        var scalars = new List<int>(value.Length);
        for (var index = 0; index < value.Length;)
        {
            if (!Rune.TryGetRuneAt(value, index, out var scalar) || scalar.Value == 0xFFFE)
            {
                throw new ArgumentException("The name is not valid input for the V1 key.", nameof(value));
            }
            scalars.Add(scalar.Value);
            index += scalar.Utf16SequenceLength;
        }
        return scalars;
    }

    private static List<int> NormalizeNfc(ReadOnlySpan<int> input)
    {
        var ordered = new List<int>(input.Length);
        foreach (var scalar in input) { AppendDecomposed(ordered, scalar); }

        var starterIndex = -1;
        var precedingClass = 0;
        var count = 0;
        foreach (var scalar in CollectionsMarshal.AsSpan(ordered))
        {
            var combiningClass = CombiningClass(scalar);
            if (starterIndex >= 0 && (precedingClass == 0 || precedingClass < combiningClass)
                && TryCompose(ordered[starterIndex], scalar, out var composite))
            {
                ordered[starterIndex] = composite;
                continue;
            }

            if (combiningClass == 0) { starterIndex = count; }
            ordered[count++] = scalar;
            precedingClass = combiningClass;
        }
        ordered.RemoveRange(count, ordered.Count - count);
        return ordered;
    }

    private static void AppendDecomposed(List<int> ordered, int scalar)
    {
        if (scalar is >= HangulStart and < HangulStart + SyllableCount)
        {
            var offset = scalar - HangulStart;
            ordered.Add(LeadingStart + offset / SyllablesPerLeading);
            ordered.Add(VowelStart + offset % SyllablesPerLeading / TrailingCount);
            if (offset % TrailingCount != 0) { ordered.Add(TrailingStart + offset % TrailingCount); }
            return;
        }

        var table = UnicodeV1Tables.Decompositions;
        var index = FindRow(table, 3, scalar);
        if (index >= 0)
        {
            AppendDecomposed(ordered, table[index + 1]);
            if (table[index + 2] >= 0) { AppendDecomposed(ordered, table[index + 2]); }
            return;
        }

        // Do not cross a starter or exchange marks with equal combining classes.
        var insertion = ordered.Count;
        var combiningClass = CombiningClass(scalar);
        if (combiningClass != 0)
        {
            while (insertion > 0 && CombiningClass(ordered[insertion - 1]) > combiningClass) { insertion--; }
        }
        ordered.Insert(insertion, scalar);
    }

    private static bool TryCompose(int first, int second, out int composite)
    {
        if (first is >= LeadingStart and < LeadingStart + LeadingCount
            && second is >= VowelStart and < VowelStart + VowelCount)
        {
            composite = HangulStart + (first - LeadingStart) * SyllablesPerLeading + (second - VowelStart) * TrailingCount;
            return true;
        }
        if (first is >= HangulStart and < HangulStart + SyllableCount
            && (first - HangulStart) % TrailingCount == 0
            && second is > TrailingStart and < TrailingStart + TrailingCount)
        {
            composite = first + second - TrailingStart;
            return true;
        }

        var table = UnicodeV1Tables.Compositions;
        var index = FindRow(table, 3, first, second);
        composite = index < 0 ? 0 : table[index + 2];
        return index >= 0;
    }

    private static int FindRow(ReadOnlySpan<int> table, int width, int first, int? second = null)
    {
        var low = 0;
        var high = table.Length / width - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var offset = middle * width;
            var comparison = table[offset].CompareTo(first);
            if (comparison == 0 && second.HasValue) { comparison = table[offset + 1].CompareTo(second.Value); }
            if (comparison == 0) { return offset; }
            if (comparison < 0) { low = middle + 1; }
            else { high = middle - 1; }
        }
        return -1;
    }

    private static int Lookup(ReadOnlySpan<int> table, int scalar, int fallback)
    {
        var index = FindRow(table, 2, scalar);
        return index < 0 ? fallback : table[index + 1];
    }

    private static int CombiningClass(int scalar) => Lookup(UnicodeV1Tables.CombiningClasses, scalar, 0);

    private static bool IsWhitespace(int scalar) => FindRow(UnicodeV1Tables.Whitespace, 1, scalar) >= 0;

    private static string ToText(List<int> scalars)
    {
        var text = new StringBuilder(scalars.Count);
        Span<char> buffer = stackalloc char[2];
        foreach (var scalar in scalars) { text.Append(buffer[..new Rune(scalar).EncodeToUtf16(buffer)]); }
        return text.ToString();
    }
}
