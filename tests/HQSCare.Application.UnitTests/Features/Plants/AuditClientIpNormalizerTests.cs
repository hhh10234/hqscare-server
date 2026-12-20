using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class AuditClientIpNormalizerTests
{
    [TestCase(null, "unknown")]
    [TestCase("", "unknown")]
    [TestCase("unknown", "unknown")]
    [TestCase("not-an-address", "unknown")]
    [TestCase("192.0.2.10", "192.0.2.10")]
    [TestCase("::ffff:192.0.2.10", "192.0.2.10")]
    [TestCase("2001:0db8:0000:0000:0000:0000:0000:0001", "2001:db8::1")]
    [TestCase("fe80::1%12", "fe80::1")]
    public void Normalize_ReturnsCanonicalAddressOrUnknown(string? input, string expected) =>
        Assert.That(AuditClientIpNormalizer.Normalize(input), Is.EqualTo(expected));
}
