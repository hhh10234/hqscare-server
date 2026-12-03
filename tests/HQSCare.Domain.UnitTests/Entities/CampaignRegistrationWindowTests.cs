using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CampaignRegistrationWindowTests
{
    private static readonly DateOnly _start = new(2026, 12, 10);

    private static (InputCampaign Campaign, CampaignItem Item) PublishedCampaign(DateOnly? start)
    {
        var result = InputCampaign.Create("Campaign", InputCampaignMode.DemandCollection, "Supplier", _start.AddDays(10), registrationStartDate: start);
        Assert.That(result.IsSuccess, Is.True);
        var campaign = result.Value;
        var item = campaign.AddItem(Guid.NewGuid(), Guid.NewGuid(), 1m);
        Assert.That(item.IsSuccess, Is.True);
        Assert.That(campaign.Publish(_start.AddDays(-2)).IsSuccess, Is.True);
        return (campaign, item.Value);
    }

    [Test]
    public void Create_CodeIsDerivedFromIdAndIndependentDeliveryDateIsPreserved()
    {
        var id = Guid.NewGuid();
        var expected = _start.AddDays(30);
        var result = InputCampaign.Create("Campaign", InputCampaignMode.DemandCollection, "Supplier", _start,
            id: id, registrationStartDate: _start, expectedDeliveryDate: expected);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.CampaignCode, Is.EqualTo("IC-" + id.ToString("N").ToUpperInvariant()));
            Assert.That(result.Value.CampaignCode, Has.Length.EqualTo(35));
            Assert.That(result.Value.RegistrationStartDate, Is.EqualTo(_start));
            Assert.That(result.Value.ExpectedDeliveryDate, Is.EqualTo(expected));
        });
    }

    [Test]
    public void Create_StartAfterDeadline_IsRejected()
    {
        var result = InputCampaign.Create("Campaign", InputCampaignMode.DemandCollection, "Supplier", _start, registrationStartDate: _start.AddDays(1));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.InvalidRegistrationPeriod));
    }

    [TestCase(-1, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    public void Register_RespectsStartDateBoundary(int offset, bool succeeds)
    {
        var (campaign, item) = PublishedCampaign(_start);
        var result = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 1m, _start.AddDays(offset), campaign);
        Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
        if (!succeeds)
        {
            Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.RegistrationNotStarted));
        }
    }

    [Test]
    public void LegacyCampaign_UnknownStart_KeepsPriorRegistrationBehavior()
    {
        var (campaign, item) = PublishedCampaign(null);
        Assert.That(InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 1m, _start.AddDays(-1), campaign).IsSuccess, Is.True);
    }

    [Test]
    public void ExistingDemand_BeforeStart_CannotUpdateWithdrawOrRestore()
    {
        var (campaign, item) = PublishedCampaign(_start);
        var created = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 2m, _start, campaign);
        Assert.That(created.IsSuccess, Is.True);
        var demand = created.Value;
        Assert.Multiple(() =>
        {
            Assert.That(demand.UpdateQuantity(3m, campaign, _start.AddDays(-1)).Error, Is.EqualTo(InputCampaignErrors.RegistrationNotStarted));
            Assert.That(demand.Withdraw(campaign, _start.AddDays(-1)).Error, Is.EqualTo(InputCampaignErrors.RegistrationNotStarted));
            Assert.That(demand.RestoreDemand(4m, campaign, _start.AddDays(-1)).Error, Is.EqualTo(InputCampaignErrors.RegistrationNotStarted));
            Assert.That(demand.RequestedQuantity, Is.EqualTo(2m));
        });
    }
}
