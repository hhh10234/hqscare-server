using HQSCare.Application.Features.Orchards.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards.Common;

[TestFixture]
public class RowVersionHelperTests
{
    [Test]
    public void ToBase64_WhenNull_ShouldReturnEmptyString()
    {
        var result = RowVersionHelper.ToBase64(null);
        Assert.That(result, Is.EqualTo(string.Empty));
    }

    [Test]
    public void ToBase64_WhenValidBytes_ShouldReturnBase64()
    {
        var bytes = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 };
        var result = RowVersionHelper.ToBase64(bytes);
        Assert.That(result, Is.EqualTo(Convert.ToBase64String(bytes)));
    }

    [Test]
    public void FromBase64_WhenValid8ByteBase64_ShouldReturnBytes()
    {
        var original = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var base64 = Convert.ToBase64String(original);

        var result = RowVersionHelper.FromBase64(base64);

        Assert.That(result, Is.EqualTo(original));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not_base_64!")]
    [TestCase("AAAA")] // valid base64 but only 3 bytes
    public void FromBase64_WhenInvalid_ShouldReturnNull(string? input)
    {
        var result = RowVersionHelper.FromBase64(input);
        Assert.That(result, Is.Null);
    }

    [Test]
    public void IsValidRowVersion_ShouldValidateCorrectly()
    {
        var valid = Convert.ToBase64String(new byte[8]);
        Assert.Multiple(() =>
        {
            Assert.That(RowVersionHelper.IsValidRowVersion(valid), Is.True);
            Assert.That(RowVersionHelper.IsValidRowVersion("invalid"), Is.False);
            Assert.That(RowVersionHelper.IsValidRowVersion(null), Is.False);
        });
    }
}
