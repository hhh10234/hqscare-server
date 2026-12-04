using HQSCare.Infrastructure.Persistence;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NormalizedNameKeyTests
{
    [TestCase("  BƯỞI\tNAM  ", "Bưởi Nam", true)]
    [TestCase("J̌", "ǰ", true)]
    [TestCase("Khubưởi", "Khu bưởi", false)]
    [TestCase("Bưởi", "Buoi", false)]
    [TestCase("Name-1", "Name－1", false)]
    [TestCase("Name", "Name\u0000", false)]
    [TestCase("Name", "Name​", false)]
    [TestCase("Name", "Name﻿", false)]
    [TestCase("Name\U0001F34A", "Name\U0001F34B", false)]
    public void Encode_WhenNamesAreEquivalentOrDistinct_PreservesCanonicalEquality(
        string left, string right, bool expectedEqual)
    {
        var leftKey = NormalizedNameKey.Encode(left);
        var rightKey = NormalizedNameKey.Encode(right);

        Assert.Multiple(() =>
        {
            Assert.That(leftKey.SequenceEqual(rightKey), Is.EqualTo(expectedEqual));
            Assert.That(leftKey[^1], Is.EqualTo(1));
            Assert.That(rightKey[^1], Is.EqualTo(1));
        });
    }

    [Test]
    public void Encode_WhenNormalizationExpandsTheName_StoresEveryUtf16Unit()
    {
        var key = NormalizedNameKey.Encode(new string('̈́', 150));
        byte[] combiningPair = [0x08, 0x03, 0x01, 0x03];
        var expected = Enumerable.Repeat(combiningPair, 150).SelectMany(pair => pair).Append((byte)1);

        Assert.That(key, Is.EqualTo(expected));
    }

    [TestCase(0xD800)]
    [TestCase(0xDC00)]
    public void Encode_WithMalformedUtf16_DoesNotUseReplacementCharacters(int codeUnit)
    {
        var name = $"Name{(char)codeUnit}";

        Assert.That(() => NormalizedNameKey.Encode(name), Throws.TypeOf<ArgumentException>());
    }
}
