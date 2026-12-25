using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.7 §A4: optional substandard purchase price ("giá mua hàng dưới chuẩn"); F3: never forces reconfirmation.
[TestFixture]
public class SupplyRequestDowngradedPriceTests
{
    private static readonly DateOnly _today = new(2026, 12, 20);
    private static readonly DateOnly _response = new(2026, 12, 25);
    private static readonly DateOnly _delivery = new(2026, 12, 31);

    private static (OrchardSupplyRequest Request, SupplyRequestItem Item) Published(decimal? downgraded = 8_000m)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-DG").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _response, _delivery, 12_000m, downgraded).Value;
        request.Publish(_today);
        return (request, item);
    }

    [Test]
    public void AddItem_DowngradedPriceBelowMemberPrice_IsStored()
    {
        Assert.That(Published().Item.DowngradedMemberPrice, Is.EqualTo(8_000m));
    }

    [TestCase("12000")]
    [TestCase("13000")]
    [TestCase("0")]
    [TestCase("100.005")]
    public void AddItem_InvalidDowngradedPrice_Fails(string price)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-DG").Value;
        var result = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _response, _delivery, 12_000m,
            decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.DowngradedPriceInvalid"));
    }

    [Test]
    public void AddItem_DowngradedPriceWithoutMemberPrice_IsAllowed()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-DG").Value;
        Assert.That(request.AddItem(Guid.NewGuid(), 10m, "Grade A", _response, _delivery, null, 5_000m).IsSuccess, Is.True);
    }

    [Test]
    public void UpdateDraft_DowngradedPrice_IsApplied()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-DG").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _response, _delivery, 12_000m).Value;
        var result = request.UpdateDraft(null, [new SupplyRequestDraftItem(item.Id, item.ContractItemId, 10m, "Grade A", _response, _delivery,
            12_000m, 7_500m)]);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(item.DowngradedMemberPrice, Is.EqualTo(7_500m));
    }

    [Test]
    public void ApplyChanges_LowerDowngradedPrice_DoesNotRaiseTermsVersion()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, null, 6_000m)], _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.DowngradedMemberPrice, Is.EqualTo(6_000m));
            Assert.That(item.TermsVersion, Is.EqualTo(1));
            Assert.That(result.Value[0].ReconfirmationRequired, Is.False);
            Assert.That(result.Value[0].After.DowngradedMemberPrice, Is.EqualTo(6_000m));
        });
    }

    [Test]
    public void ApplyChanges_MemberPriceBelowDowngradedPrice_Fails()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, 7_000m)], _today);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.DowngradedPriceInvalid"));
        Assert.That(item.MemberPurchasePrice, Is.EqualTo(12_000m));
    }

    [Test]
    public void ApplyChanges_SameDowngradedPrice_FailsNoChanges()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, null, 8_000m)], _today);
        Assert.That(result.Error.Code, Is.EqualTo("OrchardSupplyRequest.NoChanges"));
    }
}
