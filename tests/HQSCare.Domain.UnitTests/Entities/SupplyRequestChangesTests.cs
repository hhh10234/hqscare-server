using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.5 §2: post-publish changes (GBR-123), early close and member purchase price (GBR-124);
// AMENDMENT-v0.6 §1: terms version (GBR-131).
[TestFixture]
public class SupplyRequestChangesTests
{
    private static readonly DateOnly _today = new(2026, 12, 5);

    private static (OrchardSupplyRequest Request, SupplyRequestItem Item) Published(decimal? price = 12_000m)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 20), price).Value;
        request.Publish(_today);
        return (request, item);
    }

    [TestCase("0.01")]
    [TestCase("12345.50")]
    [TestCase("9999999999999999.99")]
    public void AddItem_ValidMemberPurchasePrice_IsStored(string price)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var result = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _today, _today, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.MemberPurchasePrice, Is.EqualTo(decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestCase("0")]
    [TestCase("-0.01")]
    [TestCase("1.005")]
    [TestCase("10000000000000000")]
    public void AddItem_InvalidMemberPurchasePrice_Fails(string price)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var result = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _today, _today, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.MemberPurchasePriceInvalid"));
        Assert.That(request.SupplyRequestItems, Is.Empty);
    }

    [Test]
    public void UpdateDraft_MemberPurchasePrice_IsApplied()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _today, _today).Value;
        var result = request.UpdateDraft(null, [new SupplyRequestDraftItem(item.Id, item.ContractItemId, 10m, "Grade A", _today, _today, 8_500m)]);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(item.MemberPurchasePrice, Is.EqualTo(8_500m));
    }

    [TestCase(15, null)]
    [TestCase(20, null)]
    [TestCase(10, "OrchardSupplyRequest.NoChanges")]
    [TestCase(9, "SupplyRequestItem.ResponseDeadlineNotExtended")]
    [TestCase(21, "SupplyRequestItem.ResponseDeadlineExceedsDelivery")]
    public void ApplyChanges_ResponseDeadline_FollowsGbr123(int day, string? code)
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, new DateOnly(2026, 12, day), null, null, null)], _today);
        if (code is null)
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.ResponseDeadline, Is.EqualTo(new DateOnly(2026, 12, day)));
            return;
        }
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(item.ResponseDeadline, Is.EqualTo(new DateOnly(2026, 12, 10)));
    }

    [Test]
    public void ApplyChanges_ExpiredItemExtendedToPast_FailsInPast()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 20), 1m).Value;
        request.Publish(new DateOnly(2026, 11, 30));
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, new DateOnly(2026, 12, 4), null, null, null)], _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.ResponseDeadlineInPast"));
    }

    [Test]
    public void ApplyChanges_ExpiredItemExtendedToToday_Succeeds()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 20), 1m).Value;
        request.Publish(new DateOnly(2026, 11, 30));
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, _today, null, null, null)], _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(item.ResponseDeadline, Is.EqualTo(_today));
    }

    // The orchards and the cooperative may agree on another day after publishing: earlier or later, from today and never before the
    // response deadline of the item (GBR-123). It is not a term to accept again (GBR-131).
    [TestCase(25, null)]
    [TestCase(12, null)]
    [TestCase(10, null)]
    [TestCase(20, "OrchardSupplyRequest.NoChanges")]
    [TestCase(9, "SupplyRequestItem.ResponseDeadlineExceedsDelivery")]
    [TestCase(4, "SupplyRequestItem.DeliveryDeadlineInPast")]
    public void ApplyChanges_DeliveryDeadline_FollowsGbr123(int day, string? code)
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, null, DeliveryDeadline: new DateOnly(2026, 12, day))], _today);
        Assert.That(result.IsSuccess, Is.EqualTo(code is null));
        Assert.That(item.DeliveryDeadline, Is.EqualTo(new DateOnly(2026, 12, code is null ? day : 20)));
        Assert.That(item.TermsVersion, Is.EqualTo(1));
        if (code is not null)
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            return;
        }
        Assert.That(result.Value.Single().Before.DeliveryDeadline, Is.EqualTo(new DateOnly(2026, 12, 20)));
        Assert.That(result.Value.Single().After.DeliveryDeadline, Is.EqualTo(new DateOnly(2026, 12, day)));
    }

    // A response deadline that passed long ago does not stand in the way, and both deadlines may move together.
    [Test]
    public void ApplyChanges_DeliveryDeadline_WorksAfterRegistrationAndTogetherWithTheResponseDeadline()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), 1m).Value;
        request.Publish(new DateOnly(2026, 11, 30));
        Assert.That(request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, null, DeliveryDeadline: _today)], _today).IsSuccess, Is.True);
        Assert.That(item.ResponseDeadline, Is.EqualTo(new DateOnly(2026, 12, 1)));
        var both = new DateOnly(2026, 12, 15);
        Assert.That(request.ApplyChanges([new SupplyRequestItemChange(item.Id, both, null, null, null, DeliveryDeadline: both)], _today).IsSuccess, Is.True);
        Assert.That(item.ResponseDeadline, Is.EqualTo(both));
        Assert.That(item.DeliveryDeadline, Is.EqualTo(both));
    }

    [Test]
    public void ApplyChanges_IncreaseWithActiveCommitments_Succeeds()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, 15m, null, null)], _today);
        Assert.That(result.IsSuccess, Is.True);
        var revision = result.Value.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.QuantityNeeded, Is.EqualTo(15m));
            Assert.That(revision.ItemId, Is.EqualTo(item.Id));
            Assert.That(revision.Before.QuantityNeeded, Is.EqualTo(10m));
            Assert.That(revision.After.QuantityNeeded, Is.EqualTo(15m));
        });
    }

    // AMENDMENT-v0.6 §1 (D1, D2): every change is allowed with commitments; only new criteria or a lower price raise the terms version.
    [TestCase("decrease", 1)]
    [TestCase("quality", 2)]
    [TestCase("price-lower", 2)]
    [TestCase("price-higher", 1)]
    [TestCase("deadline", 1)]
    public void ApplyChanges_TermsVersion_FollowsGbr131(string variant, int expectedVersion)
    {
        var (request, item) = Published();
        var change = variant switch
        {
            "decrease" => new SupplyRequestItemChange(item.Id, null, 9m, null, null),
            "quality" => new SupplyRequestItemChange(item.Id, null, null, "Grade B", null),
            "price-lower" => new SupplyRequestItemChange(item.Id, null, null, null, 11_999.99m),
            "price-higher" => new SupplyRequestItemChange(item.Id, null, null, null, 13_000m),
            _ => new SupplyRequestItemChange(item.Id, new DateOnly(2026, 12, 15), null, null, null)
        };
        var result = request.ApplyChanges([change], _today);
        Assert.That(result.IsSuccess, Is.True);
        var revision = result.Value.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.TermsVersion, Is.EqualTo(expectedVersion));
            Assert.That(revision.TermsVersionBefore, Is.EqualTo(1));
            Assert.That(revision.TermsVersionAfter, Is.EqualTo(expectedVersion));
            Assert.That(revision.ReconfirmationRequired, Is.EqualTo(expectedVersion == 2));
        });
    }

    [Test]
    public void ApplyChanges_CriteriaAndLowerPriceTogether_BumpsOnce()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, "Grade B", 10_000m)], _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(item.TermsVersion, Is.EqualTo(2));
    }

    [Test]
    public void ApplyChanges_PriceSetFirstTime_KeepsVersion()
    {
        var (request, item) = Published(price: null);
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, 5_000m)], _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(item.TermsVersion, Is.EqualTo(1));
    }

    [Test]
    public void ApplyChanges_CriteriaOnlyWhitespaceDiffers_NoChanges()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, "  Grade A  ", null)], _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("OrchardSupplyRequest.NoChanges"));
        Assert.That(item.TermsVersion, Is.EqualTo(1));
    }

    [Test]
    public void ApplyChanges_TwoSuccessiveCriteriaChanges_ReachVersionThree()
    {
        var (request, item) = Published();
        Assert.That(request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, "Grade B", null)], _today).IsSuccess, Is.True);
        Assert.That(request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, "Grade C", null)], _today).IsSuccess, Is.True);
        Assert.That(item.TermsVersion, Is.EqualTo(3));
    }

    [Test]
    public void UpdateDraft_CriteriaChange_KeepsVersionOne()
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", _today, _today, 1m).Value;
        Assert.That(request.UpdateDraft(null, [new SupplyRequestDraftItem(item.Id, item.ContractItemId, 10m, "Grade B", _today, _today, 0.5m)]).IsSuccess, Is.True);
        Assert.That(item.TermsVersion, Is.EqualTo(1));
    }

    [Test]
    public void ApplyChanges_SecondItemInvalid_FirstItemUnchanged()
    {
        var (request, first) = Published();
        var result = request.ApplyChanges(
        [
            new SupplyRequestItemChange(first.Id, null, 20m, null, null),
            new SupplyRequestItemChange(Guid.NewGuid(), null, 20m, null, null)
        ], _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.NotFound"));
        Assert.That(first.QuantityNeeded, Is.EqualTo(10m));
    }

    [Test]
    public void ApplyChanges_NoActiveCommitments_AllFieldsChange()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, 5m, "  Grade B  ", 0.01m)], _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.QuantityNeeded, Is.EqualTo(5m));
            Assert.That(item.QualityCriteria, Is.EqualTo("Grade B"));
            Assert.That(item.MemberPurchasePrice, Is.EqualTo(0.01m));
        });
    }

    [Test]
    public void ApplyChanges_SameValues_FailsNoChanges()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, item.ResponseDeadline, 10m, "Grade A", 12_000m)], _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("OrchardSupplyRequest.NoChanges"));
    }

    [Test]
    public void ApplyChanges_InvalidPrice_Fails()
    {
        var (request, item) = Published();
        var result = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, null, 0m)], _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.MemberPurchasePriceInvalid"));
    }

    [TestCase("draft", "OrchardSupplyRequest.InvalidStatusTransition")]
    [TestCase("closed", "OrchardSupplyRequest.AlreadyClosed")]
    public void ApplyChangesAndClosePublished_NotPublished_Fail(string variant, string code)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "SR-01").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 20), 1m).Value;
        if (variant == "closed")
        {
            request.Publish(_today);
            request.ClosePublished("Buyer reduced volume", DateTimeOffset.UnixEpoch);
        }
        var changed = request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, 20m, null, null)], _today);
        var closed = request.ClosePublished("Again", DateTimeOffset.UnixEpoch);
        Assert.Multiple(() =>
        {
            Assert.That(changed.Error.Code, Is.EqualTo(code));
            Assert.That(closed.Error.Code, Is.EqualTo(code));
            Assert.That(item.QuantityNeeded, Is.EqualTo(10m));
        });
    }

    [Test]
    public void ClosePublished_Published_RecordsReasonAndKeepsItems()
    {
        var (request, item) = Published();
        var at = new DateTimeOffset(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);
        var result = request.ClosePublished("  Enough supply  ", at);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(request.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(request.ClosureReason, Is.EqualTo("Enough supply"));
            Assert.That(request.ClosedAt, Is.EqualTo(at));
            Assert.That(request.SupplyRequestItems, Does.Contain(item));
        });
    }
}
