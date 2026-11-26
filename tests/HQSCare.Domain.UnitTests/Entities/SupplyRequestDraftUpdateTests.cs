using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class SupplyRequestDraftUpdateTests
{
    [Test]
    public void UpdateDraft_InvalidSecondItem_PreservesFirstItemAndNotes()
    {
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "DRAFT", "Original note").Value;
        var first = request.AddItem(Guid.NewGuid(), 10m, "Original grade", day, day.AddDays(1)).Value;
        var second = request.AddItem(Guid.NewGuid(), 20m, "Second grade", day, day.AddDays(1)).Value;
        var result = request.UpdateDraft("Must not persist",
        [
            new SupplyRequestDraftItem(first.Id, first.ContractItemId, 99m, "Changed", day, day.AddDays(1)),
            new SupplyRequestDraftItem(second.Id, second.ContractItemId, 20m, "Second grade", day.AddDays(2), day.AddDays(1))
        ]);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.ResponseDeadlineExceedsDelivery"));
            Assert.That(first.QuantityNeeded, Is.EqualTo(10m));
            Assert.That(first.QualityCriteria, Is.EqualTo("Original grade"));
            Assert.That(request.Notes, Is.EqualTo("Original note"));
            Assert.That(request.SupplyRequestItems.Select(i => i.Id), Is.EquivalentTo((Guid[])[first.Id, second.Id]));
        });
    }

    [Test]
    public void UpdateDraft_PublishedRequest_RemainsImmutable()
    {
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "DRAFT", "Original note").Value;
        var item = request.AddItem(Guid.NewGuid(), 10m, "Grade A", day, day.AddDays(1)).Value;
        request.Publish(day);
        var result = request.UpdateDraft("Changed", [new SupplyRequestDraftItem(item.Id, item.ContractItemId, 99m, "Changed", day, day)]);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("OrchardSupplyRequest.InvalidStatusTransition"));
        Assert.That(item.QuantityNeeded, Is.EqualTo(10m));
        Assert.That(request.Notes, Is.EqualTo("Original note"));
    }
}
