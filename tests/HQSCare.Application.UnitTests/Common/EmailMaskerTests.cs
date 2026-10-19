using HQSCare.Application.Common.Logging;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class EmailMaskerTests
{
    [TestCase("username@domain.com", "use***@domain.com")]
    [TestCase("abcdefg@domain.com", "abc***@domain.com")]
    [TestCase("abcdef@domain.com", "abc***@domain.com")]
    [TestCase("abcde@domain.com", "ab***@domain.com")]
    [TestCase("abcd@domain.com", "ab***@domain.com")]
    [TestCase("abc@domain.com", "a***@domain.com")]
    [TestCase("ab@x.com", "a***@x.com")]
    [TestCase("a@x.com", "***@x.com")]
    [TestCase("@domain.com", "***@domain.com")]
    [TestCase("first.last@company.org", "fir***@company.org")]
    [TestCase("first@middle@last.com", "fir***@last.com")]
    [TestCase("no-at-symbol", "***")]
    [TestCase("", "***")]
    [TestCase("   ", "***")]
    [TestCase(null, "***")]
    public void Mask_ReturnsExpectedMaskedEmail(string? input, string expected)
    {
        var result = EmailMasker.Mask(input);

        Assert.That(result, Is.EqualTo(expected));
    }
}
