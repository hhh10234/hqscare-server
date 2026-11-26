using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OutputCommitmentPrecisionTests
{
    [TestCase("1.00001")]
    [TestCase("100000000000000")]
    public void CreateAndRevise_InvalidPrecision_RejectWithoutMutation(string value)
    {
        var quantity = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        var day = new DateOnly(2026, 11, 17);
        var now = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
        var invalid = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), quantity, day, now, day);
        Assert.That(invalid.IsFailure, Is.True);
        Assert.That(invalid.Error.Code, Is.EqualTo("OutputCommitment.QuantityPrecisionInvalid"));
        var commitment = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 10m, day, now, day, "Original").Value;
        var result = commitment.Revise(quantity, day, now.AddMinutes(1), day, "Changed");
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.QuantityPrecisionInvalid"));
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(10m));
            Assert.That(commitment.CommittedAt, Is.EqualTo(now));
            Assert.That(commitment.Notes, Is.EqualTo("Original"));
        });
    }

    [Test]
    public void Create_MaximumDecimal184_AcceptsExactValue()
    {
        var day = new DateOnly(2026, 11, 17);
        var result = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 99_999_999_999_999.9999m,
            day, new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero), day);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.CommittedQuantity, Is.EqualTo(99_999_999_999_999.9999m));
    }
}
