using HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputCoordination;

[TestFixture]
public class CreateCampaignDatesValidatorTests
{
    [TestCase(null, false)]
    [TestCase(9, true)]
    [TestCase(10, true)]
    [TestCase(11, false)]
    public void NewCampaign_RequiresStartNotAfterDeadline(int? day, bool succeeds)
    {
        var input = new CreateCampaignInput("Campaign", InputCampaignMode.DemandCollection, "Supplier", new DateOnly(2026, 12, 10),
            [new CampaignItemInput(Guid.NewGuid(), Guid.NewGuid(), 1m)], RegistrationStartDate: day.HasValue ? new DateOnly(2026, 12, day.Value) : null);
        var result = new CreateInputCampaignCommandValidator().Validate(new CreateInputCampaignCommand(input));
        Assert.That(result.IsValid, Is.EqualTo(succeeds));
        if (succeeds)
        {
            Assert.That(input.ExpectedDeliveryDate, Is.Null, "Expected delivery date is optional.");
        }
    }
}
