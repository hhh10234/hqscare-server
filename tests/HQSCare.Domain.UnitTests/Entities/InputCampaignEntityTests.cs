using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class InputCampaignEntityTests
{
    private static readonly DateOnly _futureDeadline = new(2026, 11, 15);
    private static readonly Guid _productId = Guid.NewGuid();
    private static readonly Guid _unitId = Guid.NewGuid();
    private static readonly Guid _orchardId = Guid.NewGuid();

    [Test]
    public void CreateDemandCollection_ValidParameters_ShouldSucceedWithDraftStatus()
    {
        var result = InputCampaign.Create(
            "Chiến dịch phân bón vụ Đông",
            InputCampaignMode.DemandCollection,
            "Nhà cung cấp Việt Nhật",
            _futureDeadline,
            "Giao hàng tuần 4 tháng 11",
            "Ghi chú chiến dịch");

        Assert.That(result.IsSuccess, Is.True);
        var campaign = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(campaign.CampaignName, Is.EqualTo("Chiến dịch phân bón vụ Đông"));
            Assert.That(campaign.Mode, Is.EqualTo(InputCampaignMode.DemandCollection));
            Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Draft));
            Assert.That(campaign.RegistrationDeadline, Is.EqualTo(_futureDeadline));
        });
    }

    [Test]
    public void AddItem_QuantityLimitedOffer_InvalidOfferedQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create(
            "Ưu đãi thuốc BVTV",
            InputCampaignMode.QuantityLimitedOffer,
            "Công ty Bayer",
            _futureDeadline).Value;

        var result = campaign.AddItem(
            _productId,
            _unitId,
            estimatedUnitPrice: 150000m,
            offeredQuantity: 0m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputCampaignErrors.InvalidOfferedQuantityCode));
    }

    [Test]
    public void Publish_WithoutItems_ShouldFail()
    {
        var campaign = InputCampaign.Create(
            "Chiến dịch",
            InputCampaignMode.DemandCollection,
            "Nhà cung cấp",
            _futureDeadline).Value;

        var publishResult = campaign.Publish(new DateOnly(2026, 10, 27));

        Assert.That(publishResult.IsFailure, Is.True);
        Assert.That(publishResult.Error.Code, Is.EqualTo(InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadlineCode));
    }

    [Test]
    public void Publish_ValidCampaignWithItems_ShouldTransitionToOpen()
    {
        var campaign = InputCampaign.Create(
            "Chiến dịch",
            InputCampaignMode.DemandCollection,
            "Nhà cung cấp",
            _futureDeadline).Value;

        campaign.AddItem(_productId, _unitId, 120000m);

        var publishResult = campaign.Publish(new DateOnly(2026, 10, 27));

        Assert.That(publishResult.IsSuccess, Is.True);
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Open));
    }

    [Test]
    public void Publish_DeadlineEqualsCurrentDate_ShouldFail()
    {
        var today = new DateOnly(2026, 10, 27);
        var campaign = InputCampaign.Create(
            "Chiến dịch Hạn Hôm Nay",
            InputCampaignMode.DemandCollection,
            "Nhà cung cấp",
            registrationDeadline: today).Value;

        campaign.AddItem(_productId, _unitId, 100000m);

        var result = campaign.Publish(currentDate: today);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadlineCode));
    }

    [Test]
    public void CloseRegistration_PrematureDate_ShouldFail()
    {
        var today = new DateOnly(2026, 10, 27);
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        campaign.AddItem(_productId, _unitId, 100000m);
        campaign.Publish(today);

        // Closing when today <= RegistrationDeadline (FutureDeadline: 2026-11-15) must fail
        var closeResult = campaign.CloseRegistration(currentDate: today);

        Assert.That(closeResult.IsFailure, Is.True);
        Assert.That(closeResult.Error.Code, Is.EqualTo(InputCampaignErrors.CampaignNotOpenCode));
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Open));
    }

    [Test]
    public void CloseRegistration_AfterDeadline_ShouldSucceed()
    {
        var today = new DateOnly(2026, 10, 27);
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        campaign.AddItem(_productId, _unitId, 100000m);
        campaign.Publish(today);

        // Closing when currentDate > RegistrationDeadline
        var closeResult = campaign.CloseRegistration(currentDate: _futureDeadline.AddDays(1));

        Assert.That(closeResult.IsSuccess, Is.True);
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.RegistrationClosed));
    }

    [Test]
    public void InputDemand_Create_ZeroQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create(
            "Chiến dịch",
            InputCampaignMode.DemandCollection,
            "Nhà cung cấp",
            _futureDeadline).Value;

        var item = campaign.AddItem(_productId, _unitId, 120000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        var demandResult = InputDemand.Create(
            campaign.Id,
            item.Id,
            _orchardId,
            requestedQuantity: 0m,
            registrationDate: new DateOnly(2026, 10, 27),
            inputCampaign: campaign);

        Assert.That(demandResult.IsFailure, Is.True);
        Assert.That(demandResult.Error.Code, Is.EqualTo(InputDemandErrors.QuantityMustBePositiveCode));
    }

    [Test]
    public void InputDemand_Create_WhenCampaignNotOpen_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch Draft", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;

        // Campaign is Draft
        var result = InputDemand.Create(campaign.Id, item.Id, _orchardId, 100m, new DateOnly(2026, 10, 27), campaign);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputCampaignErrors.CampaignNotOpenCode));
    }

    [Test]
    public void InputDemand_Create_WhenRegistrationDeadlineExpired_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        // Registration date is after FutureDeadline
        var result = InputDemand.Create(campaign.Id, item.Id, _orchardId, 100m, _futureDeadline.AddDays(1), campaign);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputCampaignErrors.RegistrationDeadlineExpiredCode));
    }

    [Test]
    public void InputDemand_Allocate_ExceedsPurchasedQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 100m, new DateOnly(2026, 10, 27), campaign).Value;

        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        // Allocating 101 when purchased is 100
        var result = demand.Allocate(101m, item, otherDemands: []);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CampaignItemErrors.AllocationExceedsPurchasedQuantityCode));
    }

    [Test]
    public void InputDemand_Allocate_CumulativeDemandsExceedPurchased_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand1 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;
        var demand2 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;

        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var alloc1 = demand1.Allocate(60m, item, otherDemands: []);
        Assert.That(alloc1.IsSuccess, Is.True);

        // Demand 2 allocating 60m when 60m is already allocated out of 100m -> total 120m > 100m -> Fail!
        var alloc2 = demand2.Allocate(60m, item, otherDemands: [demand1]);
        Assert.That(alloc2.IsFailure, Is.True);
        Assert.That(alloc2.Error.Code, Is.EqualTo(CampaignItemErrors.AllocationExceedsPurchasedQuantityCode));
    }

    [Test]
    public void InputDemand_Allocate_NegativeAllocatedQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;

        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var allocResult = demand.Allocate(-10m, item, otherDemands: []);
        Assert.That(allocResult.IsFailure, Is.True);
        Assert.That(allocResult.Error.Code, Is.EqualTo(InputDemandErrors.NegativeAllocatedQuantityCode));
    }

    [Test]
    public void InputDemand_Allocate_UnresolvedOrMismatchedContext_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var itemResult = campaign.AddItem(_productId, _unitId, 100000m);
        Assert.That(itemResult.IsSuccess, Is.True);
        var item = itemResult.Value;

        // Prepare foreign campaign item while still in Draft
        var otherItemResult = campaign.AddItem(Guid.NewGuid(), _unitId, 50000m);
        Assert.That(otherItemResult.IsSuccess, Is.True);
        var otherItem = otherItemResult.Value;

        var pubResult = campaign.Publish(new DateOnly(2026, 10, 27));
        Assert.That(pubResult.IsSuccess, Is.True);

        var demand = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;
        var foreignDemand = InputDemand.Create(campaign.Id, otherItem.Id, Guid.NewGuid(), 20m, new DateOnly(2026, 10, 27), campaign).Value;

        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        // 1. Null context
        var nullResult = demand.Allocate(60m, item, otherDemands: null!);
        Assert.That(nullResult.IsFailure, Is.True);
        Assert.That(nullResult.Error.Code, Is.EqualTo(CampaignItemErrors.ContextResolutionFailedCode));

        // 2. Foreign demand belonging to different campaign item
        var foreignResult = demand.Allocate(60m, item, otherDemands: [foreignDemand]);
        Assert.That(foreignResult.IsFailure, Is.True);
        Assert.That(foreignResult.Error.Code, Is.EqualTo(CampaignItemErrors.ContextResolutionFailedCode));
    }

    [Test]
    public void InputDemand_Allocate_EmptyExistingDemands_CannotBypassItemDemands()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand1 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;
        var demand2 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 27), campaign).Value;

        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var alloc1 = demand1.Allocate(60m, item, otherDemands: []);
        Assert.That(alloc1.IsSuccess, Is.True);

        // Demand 2 attempts to pass empty otherDemands: [] to bypass demand1 attached to item
        var alloc2 = demand2.Allocate(60m, item, otherDemands: []);
        Assert.That(alloc2.IsFailure, Is.True);
        Assert.That(alloc2.Error.Code, Is.EqualTo(CampaignItemErrors.AllocationExceedsPurchasedQuantityCode));
    }

    [Test]
    public void InputCampaign_ConfirmPurchase_AutoAllocate_WhenPurchasedEqualsRequested()
    {
        var campaign = InputCampaign.Create("Chiến dịch Auto", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        var demand1 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 60m, new DateOnly(2026, 10, 28), campaign).Value;
        var demand2 = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 40m, new DateOnly(2026, 10, 28), campaign).Value;

        campaign.CloseRegistration(_futureDeadline.AddDays(1));
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        // Setup prior valid allocation on demand2 (100m equal to total purchased)
        var priorAllocResult = demand2.Allocate(100m, item, otherDemands: [demand1]);
        Assert.That(priorAllocResult.IsSuccess, Is.True);
        Assert.That(demand2.AllocatedQuantity, Is.EqualTo(100m));

        var confirmResult = campaign.ConfirmPurchase([demand1, demand2]);

        Assert.That(confirmResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Purchased));
            Assert.That(demand1.AllocatedQuantity, Is.EqualTo(60m));
            Assert.That(demand2.AllocatedQuantity, Is.EqualTo(40m));
        });
    }

    [Test]
    public void InputCampaign_ConfirmPurchase_ResolvedEmptyDemands_ShouldSucceedWithoutMinimumDemandConstraint()
    {
        var campaign = InputCampaign.Create("Chiến dịch No Demands", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        campaign.CloseRegistration(_futureDeadline.AddDays(1));

        // Negotiated purchase with 0 demands registered (totalRequested = 0, PurchasedQuantity = 100m)
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var confirmResult = campaign.ConfirmPurchase([]);

        Assert.That(confirmResult.IsSuccess, Is.True);
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Purchased));
    }

    [Test]
    public void InputCampaign_ConfirmPurchase_UnresolvedOrForeignCampaignDemands_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch Validation", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        campaign.CloseRegistration(_futureDeadline.AddDays(1));
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        // 1. Null context
        var nullResult = campaign.ConfirmPurchase(null!);
        Assert.That(nullResult.IsFailure, Is.True);
        Assert.That(nullResult.Error.Code, Is.EqualTo(InputCampaignErrors.ContextResolutionFailedCode));

        // 2. Foreign demand belonging to another campaign
        var otherCampaign = InputCampaign.Create("Khác", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var otherItem = otherCampaign.AddItem(_productId, _unitId, 100000m).Value;
        otherCampaign.Publish(new DateOnly(2026, 10, 27));
        var foreignDemand = InputDemand.Create(otherCampaign.Id, otherItem.Id, Guid.NewGuid(), 50m, new DateOnly(2026, 10, 27), otherCampaign).Value;

        var foreignResult = campaign.ConfirmPurchase([foreignDemand]);
        Assert.That(foreignResult.IsFailure, Is.True);
        Assert.That(foreignResult.Error.Code, Is.EqualTo(InputCampaignErrors.ContextResolutionFailedCode));
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.RegistrationClosed));
    }

    [Test]
    public void SupplierDelivery_AddLine_ShouldAttachLineWithReceivedQuantity()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);
        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-001", new DateOnly(2026, 11, 20)).Value;

        var lineResult = delivery.AddLine(item.Id, receivedQuantity: 100m, campaignItem: item, priorReceivedOtherDeliveries: 0m, note: "Đợt 1");

        Assert.That(lineResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(delivery.SupplierDeliveryLines, Has.Count.EqualTo(1));
            Assert.That(delivery.SupplierDeliveryLines.First().ReceivedQuantity, Is.EqualTo(100m));
        });
    }

    [Test]
    public void SupplierDelivery_AddLine_NonPositiveReceivedQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);
        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-POS", new DateOnly(2026, 11, 20)).Value;

        var zeroResult = delivery.AddLine(item.Id, receivedQuantity: 0m, campaignItem: item, priorReceivedOtherDeliveries: 0m);
        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ReceivedQuantityMustBePositiveCode));

        var negativeResult = delivery.AddLine(item.Id, receivedQuantity: -10m, campaignItem: item, priorReceivedOtherDeliveries: 0m);
        Assert.That(negativeResult.IsFailure, Is.True);
        Assert.That(negativeResult.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ReceivedQuantityMustBePositiveCode));

        // Also verify SupplierDeliveryLine.Create static factory
        var factoryZero = SupplierDeliveryLine.Create(delivery.Id, item.Id, receivedQuantity: 0m);
        Assert.That(factoryZero.IsFailure, Is.True);
        Assert.That(factoryZero.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ReceivedQuantityMustBePositiveCode));

        var factoryNegative = SupplierDeliveryLine.Create(delivery.Id, item.Id, receivedQuantity: -5m);
        Assert.That(factoryNegative.IsFailure, Is.True);
        Assert.That(factoryNegative.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ReceivedQuantityMustBePositiveCode));
    }

    [Test]
    public void SupplierDelivery_AddLine_NegativePriorReceivedQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);
        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-PRIOR-NEG", new DateOnly(2026, 11, 20)).Value;

        var result = delivery.AddLine(item.Id, receivedQuantity: 10m, campaignItem: item, priorReceivedOtherDeliveries: -5m);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SupplierDeliveryErrors.InvalidPriorReceivedQuantityCode));
    }

    [Test]
    public void SupplierDelivery_AddLine_ExcessWithoutNote_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-EXCESS", new DateOnly(2026, 11, 20)).Value;

        // Receiving 120 > 100 without note on delivery voucher
        var result = delivery.AddLine(item.Id, receivedQuantity: 120m, campaignItem: item, priorReceivedOtherDeliveries: 0m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ExcessDeliveryNoteRequiredCode));
    }

    [Test]
    public void SupplierDelivery_AddLine_CumulativeExcessAcrossDeliveriesWithoutNote_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var deliveryA = SupplierDelivery.Create(campaign.Id, "DELIV-A", new DateOnly(2026, 11, 20)).Value;
        var lineA = deliveryA.AddLine(item.Id, 60m, item, priorReceivedOtherDeliveries: 0m);
        Assert.That(lineA.IsSuccess, Is.True);

        var deliveryB = SupplierDelivery.Create(campaign.Id, "DELIV-B", new DateOnly(2026, 11, 21)).Value; // Note is null
        // Delivery B has prior from other deliveries = 60m, adds 60m -> cumulative is 120m > 100m and deliveryB.Note is null -> Fail!
        var lineB = deliveryB.AddLine(item.Id, 60m, item, priorReceivedOtherDeliveries: 60m);
        Assert.That(lineB.IsFailure, Is.True);
        Assert.That(lineB.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ExcessDeliveryNoteRequiredCode));
    }

    [Test]
    public void SupplierDelivery_AddLine_ExcessReceiptWithNoteButWithoutConfirmation_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-CONFIRM", new DateOnly(2026, 11, 20), "Giao vuot muc do NCC du").Value;

        // Receiving 120 > 100 with voucher Note but confirmedExcess is false
        var result = delivery.AddLine(item.Id, receivedQuantity: 120m, campaignItem: item, priorReceivedOtherDeliveries: 0m, confirmedExcess: false);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SupplierDeliveryErrors.ExcessReceiptConfirmationRequiredCode));
    }

    [Test]
    public void SupplierDelivery_AddLine_CumulativeExcessWithVoucherNoteAndConfirmation_ShouldSucceed()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        item.RecordPurchase(purchasedQuantity: 100m, unitPrice: 95000m);

        var deliveryA = SupplierDelivery.Create(campaign.Id, "DELIV-A", new DateOnly(2026, 11, 20)).Value;
        deliveryA.AddLine(item.Id, 60m, item, priorReceivedOtherDeliveries: 0m);

        // Delivery B has Note explaining excess AND explicit confirmation
        var deliveryB = SupplierDelivery.Create(campaign.Id, "DELIV-B", new DateOnly(2026, 11, 21), "Nha cung cap giao du 20kg bu hao hut").Value;
        var lineB = deliveryB.AddLine(item.Id, 60m, item, priorReceivedOtherDeliveries: 60m, confirmedExcess: true);
        Assert.That(lineB.IsSuccess, Is.True);
    }

    [Test]
    public void InputHandover_AddLine_ExceedsAllocation_ShouldFail()
    {
        var handover = InputHandover.Create(Guid.NewGuid(), _orchardId, "HO-EXCEED-ALLOC", new DateOnly(2026, 11, 25)).Value;

        // Handover 100m when remaining allocation is 50m
        var result = handover.AddLine(Guid.NewGuid(), handoverQuantity: 100m, remainingAllocation: 50m, availableStock: 200m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputHandoverErrors.HandoverExceedsAllocationCode));
    }

    [Test]
    public void InputHandover_AddLine_ExceedsStock_ShouldFail()
    {
        var handover = InputHandover.Create(Guid.NewGuid(), _orchardId, "HO-EXCEED-STOCK", new DateOnly(2026, 11, 25)).Value;

        // Handover 100m when available stock is 80m
        var result = handover.AddLine(Guid.NewGuid(), handoverQuantity: 100m, remainingAllocation: 200m, availableStock: 80m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputHandoverErrors.HandoverExceedsAvailableStockCode));
    }

    [Test]
    public void InputHandover_Confirm_ShouldSetStatusConfirmedAndTimestamp()
    {
        var handover = InputHandover.Create(Guid.NewGuid(), _orchardId, "HO-001", new DateOnly(2026, 11, 25)).Value;
        var line = handover.AddLine(Guid.NewGuid(), 50m, remainingAllocation: 100m, availableStock: 100m).Value;
        var approverId = Guid.NewGuid();
        var confirmTime = DateTimeOffset.UtcNow;

        var confirmations = new Dictionary<Guid, (decimal ReceivedQuantity, string? DiscrepancyReason)>
        {
            [line.Id] = (50m, null)
        };

        var confirmResult = handover.Confirm(approverId, confirmTime, confirmations);

        Assert.That(confirmResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(handover.Status, Is.EqualTo(HandoverStatus.Confirmed));
            Assert.That(handover.ConfirmedBy, Is.EqualTo(approverId));
            Assert.That(handover.ConfirmedAt, Is.EqualTo(confirmTime));
        });
    }

    [Test]
    public void InputHandover_Confirm_PartialFailure_ShouldNotMutateAnyLine()
    {
        var handover = InputHandover.Create(Guid.NewGuid(), _orchardId, "HO-PARTIAL", new DateOnly(2026, 11, 25)).Value;
        var line1 = handover.AddLine(Guid.NewGuid(), 50m, remainingAllocation: 100m, availableStock: 100m).Value;
        var line2 = handover.AddLine(Guid.NewGuid(), 30m, remainingAllocation: 100m, availableStock: 100m).Value;

        // Line 1 has valid confirmation, line 2 has discrepancy without reason
        var confirmations = new Dictionary<Guid, (decimal ReceivedQuantity, string? DiscrepancyReason)>
        {
            [line1.Id] = (50m, null),
            [line2.Id] = (25m, null) // discrepancy 25 != 30 without reason
        };

        var result = handover.Confirm(Guid.NewGuid(), DateTimeOffset.UtcNow, confirmations);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(line1.ReceivedQuantity, Is.Null, "Line 1 must not be mutated on failure.");
            Assert.That(line2.ReceivedQuantity, Is.Null, "Line 2 must not be mutated on failure.");
            Assert.That(handover.Status, Is.EqualTo(HandoverStatus.WaitingForConfirmation));
        });
    }

    [Test]
    public void InputHandoverLine_Confirm_AfterHandoverConfirmed_ShouldFail()
    {
        var handover = InputHandover.Create(Guid.NewGuid(), _orchardId, "HO-LOCK", new DateOnly(2026, 11, 25)).Value;
        var line = handover.AddLine(Guid.NewGuid(), 50m, remainingAllocation: 100m, availableStock: 100m).Value;

        handover.Confirm(Guid.NewGuid(), DateTimeOffset.UtcNow, new Dictionary<Guid, (decimal, string?)> { [line.Id] = (50m, null) });
        Assert.That(handover.Status, Is.EqualTo(HandoverStatus.Confirmed));

        // Direct confirmation call on line after aggregate confirmed
        var secondConfirm = line.Confirm(40m, "Hao hut");
        Assert.That(secondConfirm.IsFailure, Is.True);
        Assert.That(secondConfirm.Error.Code, Is.EqualTo(InputHandoverErrors.InvalidHandoverStatusCode));
    }

    [Test]
    public void InputDemand_UpdateQuantity_CampaignNullOrMismatched_ShouldFailCampaignNotOpen()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var otherCampaign = InputCampaign.Create("Chiến dịch khác", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;

        var nullResult = demand.UpdateQuantity(80m, null!, new DateOnly(2026, 10, 28));
        Assert.That(nullResult.IsFailure, Is.True);
        Assert.That(nullResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));

        var mismatchedResult = demand.UpdateQuantity(80m, otherCampaign, new DateOnly(2026, 10, 28));
        Assert.That(mismatchedResult.IsFailure, Is.True);
        Assert.That(mismatchedResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));
    }

    [Test]
    public void InputDemand_UpdateQuantity_CampaignNotOpen_ShouldFailCampaignNotOpen()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        // Close registration -> status != Open
        campaign.CloseRegistration(_futureDeadline.AddDays(1));

        var result = demand.UpdateQuantity(80m, campaign, new DateOnly(2026, 10, 28));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));
        Assert.That(demand.RequestedQuantity, Is.EqualTo(50m));
    }

    [Test]
    public void InputDemand_UpdateQuantity_RegistrationDeadlineExpired_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var result = demand.UpdateQuantity(80m, campaign, _futureDeadline.AddDays(1));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.RegistrationDeadlineExpired));
        Assert.That(demand.RequestedQuantity, Is.EqualTo(50m));
    }

    [Test]
    public void InputDemand_UpdateQuantity_NonPositiveQuantity_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var zeroResult = demand.UpdateQuantity(0m, campaign, new DateOnly(2026, 10, 28));
        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(InputDemandErrors.QuantityMustBePositive));

        var negResult = demand.UpdateQuantity(-10m, campaign, new DateOnly(2026, 10, 28));
        Assert.That(negResult.IsFailure, Is.True);
        Assert.That(negResult.Error, Is.EqualTo(InputDemandErrors.QuantityMustBePositive));

        Assert.That(demand.RequestedQuantity, Is.EqualTo(50m));
    }

    [Test]
    public void InputDemand_UpdateQuantity_ValidParameters_ShouldSucceed()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var updateDate = new DateOnly(2026, 10, 29);
        var result = demand.UpdateQuantity(120m, campaign, updateDate);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(demand.RequestedQuantity, Is.EqualTo(120m));
            Assert.That(demand.RegistrationDate, Is.EqualTo(updateDate));
        });
    }

    [Test]
    public void InputDemand_Withdraw_CampaignNullOrMismatched_ShouldFailCampaignNotOpen()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var otherCampaign = InputCampaign.Create("Chiến dịch khác", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;

        var nullResult = demand.Withdraw(null!, new DateOnly(2026, 10, 28));
        Assert.That(nullResult.IsFailure, Is.True);
        Assert.That(nullResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));

        var mismatchedResult = demand.Withdraw(otherCampaign, new DateOnly(2026, 10, 28));
        Assert.That(mismatchedResult.IsFailure, Is.True);
        Assert.That(mismatchedResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));
    }

    [Test]
    public void InputDemand_Withdraw_CampaignNotOpen_ShouldFailCampaignNotOpen()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        campaign.CloseRegistration(_futureDeadline.AddDays(1));

        var result = demand.Withdraw(campaign, new DateOnly(2026, 10, 28));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));
        Assert.That(demand.RequestedQuantity, Is.EqualTo(50m));
    }

    [Test]
    public void InputDemand_Withdraw_RegistrationDeadlineExpired_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var result = demand.Withdraw(campaign, _futureDeadline.AddDays(1));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InputCampaignErrors.RegistrationDeadlineExpired));
        Assert.That(demand.RequestedQuantity, Is.EqualTo(50m));
    }

    [Test]
    public void InputDemand_Withdraw_ValidParameters_ShouldSucceed()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));
        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        var withdrawDate = new DateOnly(2026, 10, 29);
        var result = demand.Withdraw(campaign, withdrawDate);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(demand.RequestedQuantity, Is.EqualTo(0m));
    }

    [Test]
    public void InputDemand_Create_CampaignNullOrMismatched_ShouldFailCampaignNotOpen()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        // Case A: inputCampaign is null
        var nullCampaignResult = InputDemand.Create(
            campaign.Id,
            item.Id,
            _orchardId,
            50m,
            new DateOnly(2026, 10, 27),
            inputCampaign: null);

        Assert.That(nullCampaignResult.IsFailure, Is.True);
        Assert.That(nullCampaignResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));

        // Case B: inputCampaignId does not match inputCampaign.Id
        var mismatchResult = InputDemand.Create(
            Guid.NewGuid(),
            item.Id,
            _orchardId,
            50m,
            new DateOnly(2026, 10, 27),
            inputCampaign: campaign);

        Assert.That(mismatchResult.IsFailure, Is.True);
        Assert.That(mismatchResult.Error, Is.EqualTo(InputCampaignErrors.CampaignNotOpen));
    }

    [Test]
    public void InputDemand_Allocate_CampaignItemNullOrMismatched_ShouldFailNotFound()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        var otherItem = campaign.AddItem(Guid.NewGuid(), _unitId, 50000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        // Case A: campaignItem is null
        var nullItemResult = demand.Allocate(30m, null!, []);
        Assert.That(nullItemResult.IsFailure, Is.True);
        Assert.That(nullItemResult.Error.Code, Is.EqualTo(CampaignItemErrors.NotFoundCode));
        Assert.That(nullItemResult.Error, Is.EqualTo(CampaignItemErrors.NotFound(Guid.Empty)));

        // Case B: campaignItem ID does not match demand.CampaignItemId
        var wrongItemResult = demand.Allocate(30m, otherItem, []);
        Assert.That(wrongItemResult.IsFailure, Is.True);
        Assert.That(wrongItemResult.Error.Code, Is.EqualTo(CampaignItemErrors.NotFoundCode));
        Assert.That(wrongItemResult.Error, Is.EqualTo(CampaignItemErrors.NotFound(otherItem.Id)));
    }

    [Test]
    public void InputDemand_Allocate_WhenPurchasedQuantityNull_ShouldFail()
    {
        var campaign = InputCampaign.Create("Chiến dịch", InputCampaignMode.DemandCollection, "NCC", _futureDeadline).Value;
        var item = campaign.AddItem(_productId, _unitId, 100000m).Value;
        campaign.Publish(new DateOnly(2026, 10, 27));

        var demand = InputDemand.Create(campaign.Id, item.Id, _orchardId, 50m, new DateOnly(2026, 10, 27), campaign).Value;

        // item.PurchasedQuantity is null (RecordPurchase has not been called)
        Assert.That(item.PurchasedQuantity, Is.Null);

        var result = demand.Allocate(30m, item, []);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CampaignItemErrors.AllocationExceedsPurchasedQuantity));
    }
}
