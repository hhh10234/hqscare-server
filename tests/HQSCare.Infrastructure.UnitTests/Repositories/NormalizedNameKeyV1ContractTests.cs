using HQSCare.Infrastructure.Persistence;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NormalizedNameKeyV1ContractTests
{
    private static IEnumerable<int> V1WhitespaceCodePoints =>
    [
        0x0009, 0x000A, 0x000B, 0x000C, 0x000D, 0x0020, 0x0085, 0x00A0, 0x1680,
        0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008,
        0x2009, 0x200A, 0x2028, 0x2029, 0x202F, 0x205F, 0x3000,
    ];

    [Test]
    public void Encode_WithGlagoliticCapitalCaudateChrvi_UsesV1LowercaseMapping()
    {
        Assert.That(Convert.ToHexString(NormalizedNameKey.Encode("AⰯZ")), Is.EqualTo("61005F2C7A0001"));
    }

    [TestCase("  BƯỞI\tNAM  ", "bưởi nam", "6200B001DF1E690020006E0061006D0001")]
    [TestCase("J̌", "ǰ", "F00101")]
    [TestCase("À̕", "à̕", "E000150301")]
    [TestCase("A̅́", "a̅́", "61000503010301")]
    [TestCase("각", "각", "01AC01")]
    public void Encode_WithCanonicallyEquivalentNames_ReturnsTheSameExactKey(
        string input, string canonical, string expectedHex)
    {
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(input)), Is.EqualTo(expectedHex));
            Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(canonical)), Is.EqualTo(expectedHex));
        });
    }

    [TestCase("Bưởi", "Buoi")]
    [TestCase("Khubưởi", "Khu bưởi")]
    [TestCase("Name-1", "Name－1")]
    public void Encode_WithNonEquivalentNames_PreservesTheDistinction(string first, string second)
    {
        Assert.That(NormalizedNameKey.Encode(first), Is.Not.EqualTo(NormalizedNameKey.Encode(second)));
    }

    [TestCaseSource(nameof(V1WhitespaceCodePoints))]
    public void Encode_WithV1Whitespace_TrimsEdgesAndCollapsesRuns(int codePoint)
    {
        var whitespace = (char)codePoint;
        var input = $"{whitespace}A{whitespace}\t{whitespace}B{whitespace}";

        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(input)), Is.EqualTo("61002000620001"));
            Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(whitespace.ToString())), Is.EqualTo("01"));
        });
    }

    // Keep these code units out of the adapter's parameterized test names.
    [TestCase(0x001C, "1C0001")]
    [TestCase(0xFFFF, "FFFF01")]
    public void Encode_WithAllowedCodeUnit_PreservesItsBytes(int codeUnit, string expectedHex)
    {
        var input = ((char)codeUnit).ToString();

        Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(input)), Is.EqualTo(expectedHex));
    }

    [TestCase("", "01")]
    [TestCase("᠎", "0E1801")]
    [TestCase("​", "0B2001")]
    [TestCase("﻿", "FFFE01")]
    [TestCase("I", "690001")]
    [TestCase("İ", "300101")]
    [TestCase("İ", "300101")]
    [TestCase("ı", "310101")]
    [TestCase("AΣ", "6100C30301")]
    [TestCase("Aς", "6100C20301")]
    [TestCase("\U0001FFFE", "3FD8FEDF01")]
    [TestCase("�", "FDFF01")]
    [TestCase("\0", "000001")]
    [TestCase("A", "610001")]
    [TestCase("A\0", "6100000001")]
    public void Encode_WithV1GoldenVector_ReturnsExactUtf16LittleEndianBytes(string input, string expectedHex)
    {
        Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(input)), Is.EqualTo(expectedHex));
    }

    [TestCase(0xFFFE, "", "")]
    [TestCase(0xFFFE, "A", "Z")]
    [TestCase(0xD800, "A", "")]
    [TestCase(0xDC00, "", "Z")]
    public void Encode_WithInvalidV1Input_RejectsTheCodeUnit(int codeUnit, string prefix, string suffix)
    {
        var input = $"{prefix}{(char)codeUnit}{suffix}";

        Assert.That(() => NormalizedNameKey.Encode(input), Throws.TypeOf<ArgumentException>());
    }

    [Test]
    public void Encode_WithNull_RejectsTheCallerArgument()
    {
        Assert.That(() => NormalizedNameKey.Encode(null!), Throws.TypeOf<ArgumentNullException>());
    }

    [TestCase(100)]
    [TestCase(150)]
    public void Encode_WithExpandingBoundaryName_PreservesEveryUtf16Unit(int count)
    {
        var input = new string('̈́', count);
        var expectedHex = string.Concat(Enumerable.Repeat("08030103", count)) + "01";

        Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(input)), Is.EqualTo(expectedHex));
    }
}
