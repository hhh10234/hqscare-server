using HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.SupplementaryRequests;

[TestFixture]
public class CreateSupplementaryRequestsValidatorTests
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
    }
    private static CreateSupplementaryRequestsCommand Valid() => new(Guid.NewGuid(), Guid.NewGuid(),
        [new SupplementaryRecipient(Guid.NewGuid(), 10m)], new DateOnly(2026, 11, 22), "Replacement details", "Separate note");

    [TestCase("empty-info")]
    [TestCase("long-info")]
    [TestCase("zero")]
    [TestCase("negative")]
    [TestCase("null-quantity")]
    [TestCase("no-recipients")]
    [TestCase("null-recipients")]
    [TestCase("scale")]
    [TestCase("overflow")]
    [TestCase("duplicate")]
    [TestCase("past")]
    public void Validate_InvalidRequest_Rejects(string variant)
    {
        var request = Valid();
        request = variant switch
        {
            "empty-info" => request with { ResponseInformation = " " },
            "long-info" => request with { ResponseInformation = new string('a', 501) },
            "zero" => request with { Recipients = [request.Recipients[0] with { AdditionalQuantity = 0m }] },
            "negative" => request with { Recipients = [request.Recipients[0] with { AdditionalQuantity = -1m }] },
            "null-quantity" => request with { Recipients = [request.Recipients[0] with { AdditionalQuantity = null }] },
            "no-recipients" => request with { Recipients = [] },
            "null-recipients" => request with { Recipients = null! },
            "scale" => request with { Recipients = [request.Recipients[0] with { AdditionalQuantity = 1.00001m }] },
            "overflow" => request with { Recipients = [request.Recipients[0] with { AdditionalQuantity = 100_000_000_000_000m }] },
            "duplicate" => request with { Recipients = [request.Recipients[0], request.Recipients[0]] },
            _ => request with { DeliveryDeadline = new DateOnly(2026, 11, 21) }
        };
        var result = new CreateSupplementaryRequestsCommandValidator(new Clock()).Validate(request);
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.All(e => e.ErrorCode.StartsWith("SupplementaryRequest.", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void Validate_InformationAtLimitAndDeadlineToday_Accepts()
    {
        var result = new CreateSupplementaryRequestsCommandValidator(new Clock()).Validate(Valid() with { ResponseInformation = new string('a', 500) });
        Assert.That(result.IsValid, Is.True);
    }
}
