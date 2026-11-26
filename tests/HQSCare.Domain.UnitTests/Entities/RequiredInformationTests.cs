using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class RequiredInformationTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_MissingResponseInformation_ReturnsFailure(string? information)
    {
        var result = Create(information!);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SupplementaryRequestErrors.ResponseInformationRequired));
    }

    [Test]
    public void Create_ResponseInformationAtLimit_Succeeds()
    {
        var information = new string('a', 500);
        var result = Create(information);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.ResponseInformation, Is.EqualTo(information));
            Assert.That(result.Value.AdditionalQuantity, Is.EqualTo(10m));
            Assert.That(result.Value.Status, Is.EqualTo(SupplementaryRequestStatus.Open));
        });
    }

    [Test]
    public void Create_ResponseInformationOverLimit_ReturnsFailure()
    {
        var result = Create(new string('a', 501));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SupplementaryRequestErrors.ResponseInformationTooLong));
    }

    [Test]
    public void Create_ResponseInformation_TrimsAndPreservesNotes()
    {
        var result = Create("  Arrange replacement delivery  ");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.ResponseInformation, Is.EqualTo("Arrange replacement delivery"));
            Assert.That(result.Value.Notes, Is.EqualTo("Separate internal note"));
        });
    }

    private static Result<SupplementaryRequest> Create(string information) =>
        SupplementaryRequest.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            10m,
            new DateOnly(2026, 11, 16),
            new DateOnly(2026, 11, 17),
            0m,
            100m,
            information,
            "Separate internal note");
}
