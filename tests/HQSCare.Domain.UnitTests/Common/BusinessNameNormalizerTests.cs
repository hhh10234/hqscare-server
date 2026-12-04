using System.Text;
using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Common;

[TestFixture]
public sealed class BusinessNameNormalizerTests
{
    // TC-NORM-01: Trim leading and trailing whitespace.
    [Test]
    public void Normalize_WithLeadingAndTrailingWhitespace_TrimsEdges()
    {
        var actual = BusinessNameNormalizer.Normalize("  Khu 1  ");

        Assert.That(actual, Is.EqualTo("khu 1"));
    }

    // TC-NORM-02: Collapse consecutive .NET \s whitespace variants into a single ASCII space.
    [Test]
    public void Normalize_WithDotNetWhitespaceVariants_CollapsesToSingleAsciiSpace()
    {
        var input = $"Khu  \u0009Vườn\u000A\u000B\u000CBưởi\u000D\u0085Năm{(char)0x00A0}{(char)0x2028}{(char)0x2029}Roi";
        const string expected = "khu vườn bưởi năm roi";

        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.That(actual, Is.EqualTo(expected));
    }

    // TC-NORM-03: Preserve invisible characters not in .NET \s (U+200B zero-width space, U+FEFF BOM).
    [Test]
    public void Normalize_WithNonWhitespaceInvisibleCharacters_PreservesCharacters()
    {
        var input = $"Khu{(char)0x200B}Bưởi{(char)0xFEFF}";
        var expected = $"khu{(char)0x200B}bưởi{(char)0xFEFF}";

        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.Multiple(() =>
        {
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(string.Equals(actual, expected, StringComparison.Ordinal), Is.True);
            Assert.That(string.Equals(actual, "khu bưởi", StringComparison.Ordinal), Is.False);
            Assert.That(string.Equals(actual, "khubưởi", StringComparison.Ordinal), Is.False);
        });
    }

    // TC-NORM-04: Case-insensitive normalization yields identical lowercase Ordinal output.
    [Test]
    public void Normalize_WithDifferentCasing_ProducesIdenticalLowercaseOrdinalResult()
    {
        const string expected = "khu bưởi";

        var upper = BusinessNameNormalizer.Normalize("KHU BƯỞI");
        var title = BusinessNameNormalizer.Normalize("Khu Bưởi");
        var lower = BusinessNameNormalizer.Normalize("khu bưởi");

        Assert.Multiple(() =>
        {
            Assert.That(upper, Is.EqualTo(expected));
            Assert.That(title, Is.EqualTo(expected));
            Assert.That(lower, Is.EqualTo(expected));
            Assert.That(string.Equals(upper, title, StringComparison.Ordinal), Is.True);
            Assert.That(string.Equals(title, lower, StringComparison.Ordinal), Is.True);
        });
    }

    // TC-NORM-05: Accent-sensitive comparison preserves Vietnamese diacritics.
    [Test]
    public void Normalize_WithVietnameseAccentsVsUnaccented_PreservesAccentsAndDiffersOrdinal()
    {
        var accented = BusinessNameNormalizer.Normalize("Bưởi");
        var unaccented = BusinessNameNormalizer.Normalize("Buoi");

        Assert.Multiple(() =>
        {
            Assert.That(accented, Is.EqualTo("bưởi"));
            Assert.That(unaccented, Is.EqualTo("buoi"));
            Assert.That(string.Equals(accented, unaccented, StringComparison.Ordinal), Is.False);
        });
    }

    // TC-NORM-06: Unicode NFD and NFC canonical equivalents produce identical Ordinal output.
    [Test]
    public void Normalize_WithNfdAndNfcInputs_ProducesIdenticalNfcOrdinalOutput()
    {
        var nfdInput = $"Bu{(char)0x031B}o{(char)0x031B}{(char)0x0309}i";
        const string nfcInput = "Bưởi";
        const string expected = "bưởi";

        var nfdResult = BusinessNameNormalizer.Normalize(nfdInput);
        var nfcResult = BusinessNameNormalizer.Normalize(nfcInput);

        Assert.Multiple(() =>
        {
            Assert.That(nfdResult, Is.EqualTo(expected));
            Assert.That(nfcResult, Is.EqualTo(expected));
            Assert.That(string.Equals(nfdResult, nfcResult, StringComparison.Ordinal), Is.True);
        });
    }

    // TC-NORM-07: Preserve word boundaries without merging adjacent words.
    [Test]
    public void Normalize_WithDifferentWordBoundaries_PreservesBoundaryDifference()
    {
        var joined = BusinessNameNormalizer.Normalize("Khubưởi");
        var separated = BusinessNameNormalizer.Normalize("Khu bưởi");

        Assert.Multiple(() =>
        {
            Assert.That(joined, Is.EqualTo("khubưởi"));
            Assert.That(separated, Is.EqualTo("khu bưởi"));
            Assert.That(string.Equals(joined, separated, StringComparison.Ordinal), Is.False);
        });
    }

    // TC-NORM-08: Empty or whitespace-only input returns string.Empty without throwing.
    [TestCase("")]
    [TestCase("   \t\n  ")]
    public void Normalize_WithEmptyOrWhitespaceOnlyInput_ReturnsEmptyString(string input)
    {
        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.That(actual, Is.EqualTo(string.Empty));
    }

    // TC-NORM-09: Null input throws ArgumentNullException specifying parameter "input".
    [Test]
    public void Normalize_WithNullInput_ThrowsArgumentNullExceptionWithInputParamName()
    {
        Assert.That(
            () => BusinessNameNormalizer.Normalize(null!),
            Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("input"));
    }

    // TC-NORM-10: Unpaired UTF-16 high/low surrogates throw ArgumentException without replacement.
    [TestCase(0xD800)]
    [TestCase(0xDC00)]
    public void Normalize_WithUnpairedSurrogate_ThrowsArgumentException(int codeUnit)
    {
        var input = $"Test{(char)codeUnit}Name";

        Assert.That((int)input[4], Is.EqualTo(codeUnit));
        Assert.That(() => BusinessNameNormalizer.Normalize(input), Throws.TypeOf<ArgumentException>());
    }

    // TC-NORM-11: Digits, punctuation/symbols, and supplementary non-BMP surrogate pairs are preserved.
    [Test]
    public void Normalize_WithDigitsSymbolsAndSupplementaryEmoji_PreservesAllCharacters()
    {
        var input = $"Khu 01 - Lô A/2 {(char)0xD83C}{(char)0xDF4A}";
        var expected = $"khu 01 - lô a/2 {(char)0xD83C}{(char)0xDF4A}";

        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.That(actual, Is.EqualTo(expected));
    }

    // TC-NORM-12: NFC expansion (e.g., U+0344 -> U+0308 U+0301) preserves full expanded UTF-16 output.
    [Test]
    public void Normalize_WithNfcExpansionCharacter_PreservesFullExpandedUtf16Output()
    {
        var input = $"{(char)0x0344}";
        var expected = $"{(char)0x0308}{(char)0x0301}";

        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.Multiple(() =>
        {
            Assert.That(actual.Length, Is.EqualTo(2));
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(string.Equals(actual, expected, StringComparison.Ordinal), Is.True);
        });
    }

    // TC-NORM-13: Repeated normalization is idempotent across normalized, NFD, and supplementary inputs.
    [TestCaseSource(nameof(IdempotenceCases))]
    public void Normalize_WhenAppliedTwice_IsIdempotent(string input, string expected)
    {
        var once = BusinessNameNormalizer.Normalize(input);
        var twice = BusinessNameNormalizer.Normalize(once);

        Assert.Multiple(() =>
        {
            Assert.That(once, Is.EqualTo(expected));
            Assert.That(twice.Length, Is.EqualTo(once.Length));
            Assert.That(string.Equals(twice, once, StringComparison.Ordinal), Is.True);
        });
    }

    [Test]
    public void Normalize_WhenLowercasingEnablesComposition_ReturnsNfcEquivalentOnFirstPass()
    {
        const string decomposedUppercase = "J̌";
        const string composedLowercase = "ǰ";

        var normalized = BusinessNameNormalizer.Normalize(decomposedUppercase);

        Assert.Multiple(() =>
        {
            Assert.That(normalized, Is.EqualTo(composedLowercase));
            Assert.That(normalized.IsNormalized(NormalizationForm.FormC), Is.True);
            Assert.That(BusinessNameNormalizer.Normalize(normalized), Is.EqualTo(normalized));
            Assert.That(BusinessNameNormalizer.Normalize(composedLowercase), Is.EqualTo(normalized));
        });
    }

    [Test]
    public void Normalize_ForSupportedUnicodeScalars_FitsTheCandidateIndexBudget()
    {
        const int maxDisplayUnits = 150;
        const int terminatorBytes = 1;
        const int parentBytes = 16;
        const int candidateColumnBytes = 1683;
        const int indexBytes = 1700;
        var maxDecompositionRatio = 0m;
        var maxLowercaseRatio = 0m;
        var rejectedScalars = new List<int>();

        for (var value = 0; value <= 0x10FFFF; value++)
        {
            if (!Rune.TryCreate(value, out var rune))
            {
                continue;
            }

            var input = rune.ToString();
            // Canonical ordering changes neither the number of UTF-16 units nor their total weight.
            // Form C may compose, but its Form D is canonically equivalent to the original Form D.
            try
            {
                var decomposedUnits = input.Normalize(NormalizationForm.FormD).Length;
                var lowerUnits = input.ToLowerInvariant().Normalize(NormalizationForm.FormD).Length;
                maxDecompositionRatio = Math.Max(maxDecompositionRatio, (decimal)decomposedUnits / input.Length);
                maxLowercaseRatio = Math.Max(maxLowercaseRatio, (decimal)lowerUnits / decomposedUnits);
            }
            catch (ArgumentException) when (value is >= 0xFDD0 and <= 0xFDEF || (value & 0xFFFF) >= 0xFFFE)
            {
                // A globalization backend may reject Unicode noncharacters despite valid UTF-16.
                rejectedScalars.Add(value);
            }
        }

        // Trim/collapse do not add Form-D weight, and the final NFC cannot exceed its Form-D weight.
        var outputUnits = decimal.Ceiling(maxDisplayUnits * maxDecompositionRatio * maxLowercaseRatio);
        var keyBytes = outputUnits * sizeof(char) + terminatorBytes;
        var bytesWithParent = keyBytes + parentBytes;
        TestContext.Out.WriteLine($"Form-D ratio: {maxDecompositionRatio}; lowercase weight ratio: {maxLowercaseRatio}; output bound: {outputUnits} UTF-16 units; index budget: {bytesWithParent} bytes with parent.");
        TestContext.Out.WriteLine($"Scalars rejected by normalization: {string.Join(", ", rejectedScalars.Select(value => $"U+{value:X4}"))}.");

        Assert.Multiple(() =>
        {
            Assert.That(keyBytes, Is.LessThanOrEqualTo(candidateColumnBytes));
            Assert.That(bytesWithParent, Is.LessThanOrEqualTo(indexBytes));
        });
    }

    private static IEnumerable<TestCaseData> IdempotenceCases()
    {
        yield return new TestCaseData("  Khu   Vườn   Bưởi  ", "khu vườn bưởi")
            .SetName("Normalize_WhenAppliedTwice_IsIdempotent_WhitespaceAndCasing");
        yield return new TestCaseData($"Bu{(char)0x031B}o{(char)0x031B}{(char)0x0309}i", "bưởi")
            .SetName("Normalize_WhenAppliedTwice_IsIdempotent_Nfd");
        yield return new TestCaseData($"Khu 01 - Lô A/2 {(char)0xD83C}{(char)0xDF4A}", $"khu 01 - lô a/2 {(char)0xD83C}{(char)0xDF4A}")
            .SetName("Normalize_WhenAppliedTwice_IsIdempotent_SupplementaryEmoji");
    }

    // TC-NORM-14: Reference boundary lengths (100 and 150 UTF-16 code units) preserve exact length without truncation.
    [TestCase(100)]
    [TestCase(150)]
    public void Normalize_WithReferenceBoundaryLengths_PreservesExactUtf16LengthWithoutTruncation(int length)
    {
        var input = new string((char)0x1EAE, length);
        var expected = new string((char)0x1EAF, length);

        var actual = BusinessNameNormalizer.Normalize(input);

        Assert.Multiple(() =>
        {
            Assert.That(actual.Length, Is.EqualTo(length));
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(string.Equals(actual, expected, StringComparison.Ordinal), Is.True);
        });
    }
}
