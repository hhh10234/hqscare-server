using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OutputContractEntityTests
{
    private static readonly DateOnly _signingDate = new(2026, 10, 15);
    private static readonly DateOnly _expiryDate = new(2026, 12, 31);
    private static readonly Guid _fruitTypeId = Guid.NewGuid();
    private static readonly Guid _varietyId = Guid.NewGuid();
    private static readonly Guid _unitId = Guid.NewGuid();
    private static readonly Guid _orchardId = Guid.NewGuid();

    private static (Zone zone, CropSeason season, OutputContract contract, ContractItem contractItem, SupplyRequestItem supplyRequestItem, ContractAllocation allocation) CreateFullContext(Guid orchardId)
    {
        var geom = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
            new Coordinate(106.1, 10.1),
            new Coordinate(106.2, 10.1),
            new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2),
            new Coordinate(106.1, 10.1)
        ]);
        var zone = Zone.Create(orchardId, "Khu 1", geom);
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, new DateOnly(2026, 1, 1), 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Thu hoạch").Value;
        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            "Mùa vụ 2026",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var contract = OutputContract.Create("HD-CTX-01", "Bên Mua", _signingDate, _expiryDate).Value;
        var contractItem = contract.AddItem(_fruitTypeId, _unitId, "GlobalGAP", 1000m, 35000m, new DateOnly(2026, 12, 1), varietyId).Value;

        var supplyRequest = OrchardSupplyRequest.Create(contract.Id, "YCCU-01").Value;
        var supplyRequestItem = supplyRequest.AddItem(contractItem.Id, 1000m, "GlobalGAP", new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1)).Value;

        var allocation = ContractAllocation.Create(orchardId, supplyRequestItem.Id, 500m, _signingDate).Value;

        return (zone, season, contract, contractItem, supplyRequestItem, allocation);
    }

    [TestCase(null, "DeliveryLot.DeliveryInformationRequired")]
    [TestCase("", "DeliveryLot.DeliveryInformationRequired")]
    [TestCase("   ", "DeliveryLot.DeliveryInformationRequired")]
    public void DeliveryLot_MissingDeliveryInformation_ReturnsFailure(string? information, string code)
    {
        var result = CreateWithDeliveryInformation(information!);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
    }

    [Test]
    public void DeliveryLot_DeliveryInformationAtLimit_PreservesFullContent()
    {
        var information = new string('a', 1000);
        var result = CreateWithDeliveryInformation(information);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.DeliveryInformation, Is.EqualTo(information));
    }

    [Test]
    public void DeliveryLot_DeliveryInformationOverLimit_ReturnsFailure()
    {
        var result = CreateWithDeliveryInformation(new string('a', 1001));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(DeliveryLotErrors.DeliveryInformationTooLong));
    }

    [Test]
    public void DeliveryLot_DeliveryInformation_TrimsWithoutChangingQuality()
    {
        var result = CreateWithDeliveryInformation("  Orchard collection point  ");
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.DeliveryInformation, Is.EqualTo("Orchard collection point"));
            Assert.That(result.Value.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
            Assert.That(result.Value.AcceptedQuantity, Is.Null);
            Assert.That(result.Value.DeliveredQuantity, Is.EqualTo(10m));
        });
    }

    private static HQSCare.Domain.Common.Result<DeliveryLot> CreateWithDeliveryInformation(string information)
    {
        var (zone, season, contract, item, supply, allocation) = CreateFullContext(_orchardId);
        return DeliveryLot.Create("INFO-LOT", _orchardId, supply.Id, season.Id, zone.Id,
            new DateOnly(2026, 11, 16), 10m, new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero),
            season, zone, contract, supply, item, information, allocation);
    }

    [Test]
    public void Create_ExpiryBeforeSigning_ShouldFail()
    {
        var result = OutputContract.Create(
            "HD-2026-001",
            "Công ty Xuất Nhập Khẩu",
            _signingDate,
            new DateOnly(2026, 10, 1));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(OutputContractErrors.ExpiryDatePrecedesSigningCode));
    }

    [Test]
    public void Complete_WhenConditionsNotMet_ShouldFail()
    {
        var contract = OutputContract.Create(
            "HD-2026-001",
            "Công ty Xuất Nhập Khẩu",
            _signingDate,
            _expiryDate).Value;

        var item = contract.AddItem(
            _fruitTypeId,
            _unitId,
            qualityCriteria: "Tiêu chuẩn GlobalGAP, độ ngọt > 12 Brix",
            requiredQuantity: 1000m,
            agreedUnitPrice: 35000m,
            deliveryDeadline: new DateOnly(2026, 12, 1),
            varietyId: _varietyId).Value;

        var deliveries = new Dictionary<Guid, decimal> { [item.Id] = 500m };
        var acceptedTotals = new Dictionary<Guid, decimal> { [item.Id] = 500m };

        var completeResult = contract.Complete(
            new DateOnly(2026, 12, 5),
            "BBBG-HD001.pdf",
            deliveries,
            acceptedTotals,
            hasPendingLots: false,
            primaryFinalAttachmentId: Guid.NewGuid(),
            completedAt: DateTimeOffset.UnixEpoch);

        Assert.That(completeResult.IsFailure, Is.True);
        Assert.That(completeResult.Error.Code, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMetCode));
    }

    [Test]
    public void Complete_WhenDeliveredFull_ShouldTransitionToCompleted()
    {
        var contract = OutputContract.Create(
            "HD-2026-001",
            "Công ty Xuất Nhập Khẩu",
            _signingDate,
            _expiryDate).Value;

        var item = contract.AddItem(
            _fruitTypeId,
            _unitId,
            qualityCriteria: "Tiêu chuẩn GlobalGAP",
            requiredQuantity: 500m,
            agreedUnitPrice: 35000m,
            deliveryDeadline: new DateOnly(2026, 12, 1),
            varietyId: _varietyId).Value;

        var deliveries = new Dictionary<Guid, decimal> { [item.Id] = 500m };
        var acceptedTotals = new Dictionary<Guid, decimal> { [item.Id] = 500m };

        var completeResult = contract.Complete(
            new DateOnly(2026, 12, 5),
            "BBBG-HD001.pdf",
            deliveries,
            acceptedTotals,
            hasPendingLots: false,
            primaryFinalAttachmentId: Guid.NewGuid(),
            completedAt: DateTimeOffset.UnixEpoch);

        Assert.That(completeResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(contract.HandoverDate, Is.EqualTo(new DateOnly(2026, 12, 5)));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo("BBBG-HD001.pdf"));
        });
    }

    [Test]
    public void OutputContract_Complete_PartialFailure_ShouldNotMutateBuyerDelivery()
    {
        var contract = OutputContract.Create("HD-PARTIAL-01", "Bên Mua", _signingDate, _expiryDate).Value;
        var item1 = contract.AddItem(_fruitTypeId, _unitId, "QC 1", 100m, 30000m, _expiryDate).Value;
        var item2 = contract.AddItem(_fruitTypeId, _unitId, "QC 2", 200m, 40000m, _expiryDate).Value;

        // Item 1 meets required quantity, but Item 2 fails (100 < 200)
        var deliveries = new Dictionary<Guid, decimal> { [item1.Id] = 100m, [item2.Id] = 100m };
        var acceptedTotals = new Dictionary<Guid, decimal> { [item1.Id] = 100m, [item2.Id] = 100m };

        var result = contract.Complete(new DateOnly(2026, 12, 5), "BBBG.pdf", deliveries, acceptedTotals, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item1.QuantityDeliveredToBuyer, Is.EqualTo(0m), "Item 1 must not be mutated on failure.");
            Assert.That(item2.QuantityDeliveredToBuyer, Is.EqualTo(0m), "Item 2 must not be mutated on failure.");
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
        });
    }

    [Test]
    public void ContractItem_UpdateBuyerDelivery_WhenContractCompleted_ShouldFail()
    {
        var contract = OutputContract.Create("HD-LOCK-01", "Bên Mua", _signingDate, _expiryDate).Value;
        var item = contract.AddItem(_fruitTypeId, _unitId, "QC 1", 100m, 30000m, _expiryDate).Value;

        var deliveries = new Dictionary<Guid, decimal> { [item.Id] = 100m };
        var acceptedTotals = new Dictionary<Guid, decimal> { [item.Id] = 100m };
        contract.Complete(new DateOnly(2026, 12, 5), "BBBG.pdf", deliveries, acceptedTotals, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
        Assert.That(item.QuantityDeliveredToBuyer, Is.EqualTo(100m));

        // 1. Direct call on item with completed contract navigation
        var updateResult = item.UpdateBuyerDelivery(150m);
        Assert.That(updateResult.IsFailure, Is.True);
        Assert.That(updateResult.Error.Code, Is.EqualTo(OutputContractErrors.ContractAlreadyCompletedCode));
        Assert.That(item.QuantityDeliveredToBuyer, Is.EqualTo(100m), "Quantity must not be mutated on failure.");

        // 2. Passing an arbitrary open contract B cannot bypass completed parent contract
        var contractBOpen = OutputContract.Create("HD-OPEN-B", "Bên Mua B", _signingDate, _expiryDate).Value;
        var updateWithContractB = item.UpdateBuyerDelivery(150m, contractBOpen);
        Assert.That(updateWithContractB.IsFailure, Is.True);
        Assert.That(updateWithContractB.Error.Code, Is.EqualTo(OutputContractErrors.NotFoundCode));
        Assert.That(item.QuantityDeliveredToBuyer, Is.EqualTo(100m), "Quantity must not be mutated on failure.");

        // 3. Passing the completed contract explicitly also fails
        var updateWithCompletedContract = item.UpdateBuyerDelivery(150m, contract);
        Assert.That(updateWithCompletedContract.IsFailure, Is.True);
        Assert.That(updateWithCompletedContract.Error.Code, Is.EqualTo(OutputContractErrors.ContractAlreadyCompletedCode));
        Assert.That(item.QuantityDeliveredToBuyer, Is.EqualTo(100m), "Quantity must not be mutated on failure.");

        // 4. Standalone item with no parent contract context fails-closed
        var standaloneItem = ContractItem.Create(Guid.NewGuid(), _fruitTypeId, _unitId, "QC Standalone", 100m, 30000m, _expiryDate).Value;
        var updateStandalone = standaloneItem.UpdateBuyerDelivery(150m);
        Assert.That(updateStandalone.IsFailure, Is.True);
        Assert.That(updateStandalone.Error.Code, Is.EqualTo(OutputContractErrors.ContractAlreadyCompletedCode));
        Assert.That(standaloneItem.QuantityDeliveredToBuyer, Is.EqualTo(0m));
    }

    [Test]
    public void DeliveryLot_Create_WhenContractCompleted_ShouldFail()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);

        var deliveries = new Dictionary<Guid, decimal> { [contractItem.Id] = 1000m };
        var acceptedTotals = new Dictionary<Guid, decimal> { [contractItem.Id] = 1000m };
        contract.Complete(new DateOnly(2026, 12, 5), "BBBG.pdf", deliveries, acceptedTotals, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var lotResult = DeliveryLot.Create(
            "LOT-COMPLETED-01",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation);

        Assert.That(lotResult.IsFailure, Is.True);
        Assert.That(lotResult.Error.Code, Is.EqualTo(OutputContractErrors.ContractAlreadyCompletedCode));
    }

    [Test]
    public void DeliveryLot_Create_ExceedsDecimal184_ShouldFailMassConservation()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);

        // 10^14 = 100_000_000_000_000m > 99_999_999_999_999.9999m (14 integer digits bound)
        var lotResult = DeliveryLot.Create(
            "LOT-OVERFLOW-01",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100_000_000_000_000m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation);

        Assert.That(lotResult.IsFailure, Is.True);
        Assert.That(lotResult.Error.Code, Is.EqualTo(DeliveryLotErrors.MassConservationViolationCode));
    }

    [Test]
    public void DeliveryLot_Inspect_ExceedsDecimal184_ShouldFailMassConservation()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-DEC184-01",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation).Value;

        // Inspecting with 10^14 = 100_000_000_000_000m exceeds 14 integer digits bound
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: 100_000_000_000_000m,
            rejectedQuantity: 0m,
            qualityResult: "Qua muc",
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(inspectResult.IsFailure, Is.True);
        Assert.That(inspectResult.Error.Code, Is.EqualTo(DeliveryLotErrors.MassConservationViolationCode));
    }

    [Test]
    public void DeliveryLot_Inspect_MassConservationViolation_ShouldFail()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-2026-001",
            _orchardId,
            supplyRequestItemId: requestItem.Id,
            cropSeasonId: season.Id,
            zoneId: zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation).Value;

        // Accepted 80 + Rejected 15 = 95 != 100
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: 80m,
            rejectedQuantity: 15m,
            qualityResult: "Không đạt toàn bộ",
            grade: "Loại 1",
            rejectionReason: "Dập nát 15kg",
            disposition: new RejectionDisposition(0m, 15m, 0m, null),
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(inspectResult.IsFailure, Is.True);
        Assert.That(inspectResult.Error.Code, Is.EqualTo(DeliveryLotErrors.MassConservationViolationCode));
    }

    [Test]
    public void DeliveryLot_Inspect_DecimalOverflow_ShouldFailMassConservation()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-DEC-01",
            _orchardId,
            supplyRequestItemId: requestItem.Id,
            cropSeasonId: season.Id,
            zoneId: zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation).Value;

        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: decimal.MaxValue,
            rejectedQuantity: decimal.MaxValue,
            qualityResult: "Tràn số",
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(inspectResult.IsFailure, Is.True);
        Assert.That(inspectResult.Error.Code, Is.EqualTo(DeliveryLotErrors.MassConservationViolationCode));
    }

    [Test]
    public void DeliveryLot_Inspect_ValidQuantities_ShouldTransitionToInspected()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-2026-001",
            _orchardId,
            supplyRequestItemId: requestItem.Id,
            cropSeasonId: season.Id,
            zoneId: zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation).Value;

        var inspectorId = Guid.NewGuid();
        var inspectTime = DateTimeOffset.UtcNow;

        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: 90m,
            rejectedQuantity: 10m,
            qualityResult: "Đạt chuẩn xuất khẩu 90%",
            grade: "Loại 1",
            rejectionReason: "Dập vỏ nhẹ 10kg",
            disposition: new RejectionDisposition(0m, 10m, 0m, null),
            inspectedAt: inspectTime,
            inspectedBy: inspectorId);

        Assert.That(inspectResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
            Assert.That(lot.AcceptedQuantity, Is.EqualTo(90m));
            Assert.That(lot.RejectedQuantity, Is.EqualTo(10m));
            Assert.That(lot.InspectedBy, Is.EqualTo(inspectorId));
        });
    }

    [Test]
    public void DeliveryLot_Inspect_AlreadyInspected_ShouldFailAndPreserveData()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-REQC-001",
            _orchardId,
            supplyRequestItemId: requestItem.Id,
            cropSeasonId: season.Id,
            zoneId: zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation).Value;

        var firstInspectorId = Guid.NewGuid();
        var firstInspectTime = DateTimeOffset.UtcNow;

        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var firstInspect = lot.Inspect(
            acceptedQuantity: 90m,
            rejectedQuantity: 10m,
            qualityResult: "Dat chuan 90%",
            grade: "Loai 1",
            rejectionReason: "Dap vo 10kg",
            disposition: new RejectionDisposition(0m, 10m, 0m, null),
            inspectedAt: firstInspectTime,
            inspectedBy: firstInspectorId);

        Assert.That(firstInspect.IsSuccess, Is.True);

        // Attempt second inspection on already inspected lot
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var secondInspect = lot.Inspect(
            acceptedQuantity: 80m,
            rejectedQuantity: 20m,
            qualityResult: "Danh gia lai lan 2",
            grade: "Loai 2",
            rejectionReason: "Dap vo 20kg",
            disposition: new RejectionDisposition(0m, 20m, 0m, null),
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(secondInspect.IsFailure, Is.True);
        Assert.That(secondInspect.Error.Code, Is.EqualTo(DeliveryLotErrors.InvalidStatusForInspectionCode));
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
            Assert.That(lot.AcceptedQuantity, Is.EqualTo(90m), "Accepted quantity must remain unchanged.");
            Assert.That(lot.RejectedQuantity, Is.EqualTo(10m), "Rejected quantity must remain unchanged.");
            Assert.That(lot.QualityResult, Is.EqualTo("Dat chuan 90%"), "Quality result must remain unchanged.");
            Assert.That(lot.Grade, Is.EqualTo("Loai 1"), "Grade must remain unchanged.");
            Assert.That(lot.RejectionReason, Is.EqualTo("Dap vo 10kg"), "Rejection reason must remain unchanged.");
            Assert.That(lot.InspectedBy, Is.EqualTo(firstInspectorId), "Inspector must remain unchanged.");
            Assert.That(lot.InspectedAt, Is.EqualTo(firstInspectTime), "Inspect timestamp must remain unchanged.");
        });
    }

    [Test]
    public void DeliveryLot_Inspect_EmptyOrWhitespaceQualityResult_ShouldFailAndPreserveData()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-EMPTY-QC",
            _orchardId,
            supplyRequestItemId: requestItem.Id,
            cropSeasonId: season.Id,
            zoneId: zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation).Value;

        // Whitespace qualityResult
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: 100m,
            rejectedQuantity: 0m,
            qualityResult: "   ",
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(inspectResult.IsFailure, Is.True);
        Assert.That(inspectResult.Error.Code, Is.EqualTo(DeliveryLotErrors.QualityResultRequiredCode));
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
            Assert.That(lot.AcceptedQuantity, Is.Null, "Accepted quantity must remain null.");
            Assert.That(lot.RejectedQuantity, Is.Null, "Rejected quantity must remain null.");
            Assert.That(lot.QualityResult, Is.Null, "Quality result must remain null.");
            Assert.That(lot.InspectedBy, Is.Null, "Inspector must remain null.");
            Assert.That(lot.InspectedAt, Is.Null, "Inspect timestamp must remain null.");
        });
    }

    [Test]
    public void OutputCommitment_Create_NonPositiveQuantity_ShouldFail()
    {
        var result = OutputCommitment.Create(
            memberOrchardId: _orchardId,
            supplyRequestItemId: Guid.NewGuid(),
            committedQuantity: 0m,
            commitmentDate: new DateOnly(2026, 11, 1),
            committedAt: DateTimeOffset.UtcNow,
            responseDeadline: new DateOnly(2026, 11, 10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputCommitmentErrors.QuantityMustBePositive));
    }

    [Test]
    public void OutputCommitment_Create_DeadlineExpired_ShouldFail()
    {
        var result = OutputCommitment.Create(
            memberOrchardId: _orchardId,
            supplyRequestItemId: Guid.NewGuid(),
            committedQuantity: 100m,
            commitmentDate: new DateOnly(2026, 11, 15),
            committedAt: DateTimeOffset.UtcNow,
            responseDeadline: new DateOnly(2026, 11, 10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputCommitmentErrors.ResponseDeadlineExpired));
    }

    [Test]
    public void OutputCommitment_Create_ValidParameters_ShouldSucceed()
    {
        var memberId = _orchardId;
        var requestItemId = Guid.NewGuid();
        var commitmentDate = new DateOnly(2026, 11, 1);
        var committedAt = DateTimeOffset.UtcNow;
        var deadline = new DateOnly(2026, 11, 10);

        var result = OutputCommitment.Create(
            memberId,
            requestItemId,
            150m,
            commitmentDate,
            committedAt,
            deadline,
            notes: "  Cam ket cung ung dot 1  ");

        Assert.That(result.IsSuccess, Is.True);
        var commitment = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(commitment.MemberOrchardId, Is.EqualTo(memberId));
            Assert.That(commitment.SupplyRequestItemId, Is.EqualTo(requestItemId));
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(150m));
            Assert.That(commitment.CommitmentDate, Is.EqualTo(commitmentDate));
            Assert.That(commitment.CommittedAt, Is.EqualTo(committedAt));
            Assert.That(commitment.Notes, Is.EqualTo("Cam ket cung ung dot 1"));
        });
    }

    [Test]
    public void OutputCommitment_Revise_DeadlineExpired_ShouldFailAndPreserveData()
    {
        var commitment = OutputCommitment.Create(
            _orchardId,
            Guid.NewGuid(),
            100m,
            new DateOnly(2026, 11, 1),
            DateTimeOffset.UtcNow,
            new DateOnly(2026, 11, 10),
            notes: "Ban dau").Value;

        var reviseResult = commitment.Revise(
            newQuantity: 120m,
            currentDate: new DateOnly(2026, 11, 15),
            currentUtc: DateTimeOffset.UtcNow,
            responseDeadline: new DateOnly(2026, 11, 10),
            notes: "Sua doi muon");

        Assert.That(reviseResult.IsFailure, Is.True);
        Assert.That(reviseResult.Error, Is.EqualTo(OutputCommitmentErrors.ResponseDeadlineExpired));
        Assert.Multiple(() =>
        {
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(100m));
            Assert.That(commitment.Notes, Is.EqualTo("Ban dau"));
        });
    }

    [Test]
    public void OutputCommitment_Revise_NonPositiveQuantity_ShouldFailAndPreserveData()
    {
        var commitment = OutputCommitment.Create(
            _orchardId,
            Guid.NewGuid(),
            100m,
            new DateOnly(2026, 11, 1),
            DateTimeOffset.UtcNow,
            new DateOnly(2026, 11, 10),
            notes: "Ban dau").Value;

        var reviseResult = commitment.Revise(
            newQuantity: 0m,
            currentDate: new DateOnly(2026, 11, 5),
            currentUtc: DateTimeOffset.UtcNow,
            responseDeadline: new DateOnly(2026, 11, 10));

        Assert.That(reviseResult.IsFailure, Is.True);
        Assert.That(reviseResult.Error, Is.EqualTo(OutputCommitmentErrors.QuantityMustBePositive));
        Assert.That(commitment.CommittedQuantity, Is.EqualTo(100m));
    }

    [Test]
    public void OutputCommitment_Revise_ValidParameters_ShouldSucceed()
    {
        var commitment = OutputCommitment.Create(
            _orchardId,
            Guid.NewGuid(),
            100m,
            new DateOnly(2026, 11, 1),
            DateTimeOffset.UtcNow,
            new DateOnly(2026, 11, 10),
            notes: "Ban dau").Value;

        var newDate = new DateOnly(2026, 11, 6);
        var newUtc = DateTimeOffset.UtcNow;
        var reviseResult = commitment.Revise(
            newQuantity: 180m,
            currentDate: newDate,
            currentUtc: newUtc,
            responseDeadline: new DateOnly(2026, 11, 10),
            notes: "  Tang san luong  ");

        Assert.That(reviseResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(180m));
            Assert.That(commitment.CommitmentDate, Is.EqualTo(newDate));
            Assert.That(commitment.CommittedAt, Is.EqualTo(newUtc));
            Assert.That(commitment.Notes, Is.EqualTo("Tang san luong"));
        });
    }

    [Test]
    public void SupplementaryRequest_Create_NonPositiveQuantity_ShouldFail()
    {
        var result = SupplementaryRequest.Create(
            contractItemId: Guid.NewGuid(),
            memberOrchardId: _orchardId,
            additionalQuantity: 0m,
            requestDate: new DateOnly(2026, 11, 1),
            deliveryDeadline: new DateOnly(2026, 11, 15),
            acceptedQuantitySoFar: 50m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SupplementaryRequestErrors.AdditionalQuantityMustBePositive));
    }

    [Test]
    public void SupplementaryRequest_Create_ShortageConditionNotMet_ShouldFail()
    {
        var result = SupplementaryRequest.Create(
            contractItemId: Guid.NewGuid(),
            memberOrchardId: _orchardId,
            additionalQuantity: 20m,
            requestDate: new DateOnly(2026, 11, 1),
            deliveryDeadline: new DateOnly(2026, 11, 15),
            acceptedQuantitySoFar: 100m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SupplementaryRequestErrors.ShortageConditionNotMet));
    }

    [Test]
    public void SupplementaryRequest_Create_ValidParameters_ShouldSucceed()
    {
        var contractItemId = Guid.NewGuid();
        var requestDate = new DateOnly(2026, 11, 1);
        var deadline = new DateOnly(2026, 11, 15);

        var result = SupplementaryRequest.Create(
            contractItemId,
            _orchardId,
            30m,
            requestDate,
            deadline,
            acceptedQuantitySoFar: 60m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery",
            notes: "  Yeu cau bo sung dot 1  ");

        Assert.That(result.IsSuccess, Is.True);
        var request = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(request.ContractItemId, Is.EqualTo(contractItemId));
            Assert.That(request.MemberOrchardId, Is.EqualTo(_orchardId));
            Assert.That(request.AdditionalQuantity, Is.EqualTo(30m));
            Assert.That(request.RequestDate, Is.EqualTo(requestDate));
            Assert.That(request.DeliveryDeadline, Is.EqualTo(deadline));
            Assert.That(request.Status, Is.EqualTo(SupplementaryRequestStatus.Open));
            Assert.That(request.Notes, Is.EqualTo("Yeu cau bo sung dot 1"));
        });
    }

    [Test]
    public void DeliveryLot_Create_HarvestRecordSpecified_NullOrWrongId_ShouldFailContextResolution()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);

        // harvestRecordId is provided but harvestRecord object is null
        var nullRecordResult = DeliveryLot.Create(
            "LOT-HR-NULL",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: allocation,
            harvestRecordId: Guid.NewGuid(),
            harvestRecord: null);

        Assert.That(nullRecordResult.IsFailure, Is.True);
        Assert.That(nullRecordResult.Error, Is.EqualTo(DeliveryLotErrors.ContextResolutionFailed));
    }

    [Test]
    public void DeliveryLot_Create_HarvestRecordSpecified_MismatchedSeasonOrZone_ShouldFailHarvestRecordMismatch()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);

        var otherLifecycle = VarietyLifecycle.Create(_orchardId, season.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var otherLStage = otherLifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var otherSStage = otherLStage.AddSeasonalStage(10, "Thu hoạch").Value;
        var otherZone = Zone.Create(_orchardId, "Khu 2", zone.ZonePolygon);
        var otherSeason = CropSeason.Create(
            otherZone.Id,
            season.VarietyId,
            otherLStage.Id,
            otherLifecycle.Id,
            otherSStage.Id,
            "Mùa vụ khác",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: otherLifecycle,
            zone: otherZone).Value;

        var harvestRecord = HarvestRecord.Create(
            otherSeason.Id,
            otherZone.Id,
            _unitId,
            "KG",
            new DateOnly(2026, 11, 10),
            100m,
            otherSeason).Value;

        var mismatchedResult = DeliveryLot.Create(
            "LOT-HR-MISMATCH",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            deliveryDate: new DateOnly(2026, 11, 20),
            deliveredQuantity: 100m,
            deliveredAt: DateTimeOffset.UtcNow,
            cropSeason: season,
            zone: zone,
            outputContract: contract,
            supplyRequestItem: requestItem,
            contractItem: contractItem,
            deliveryInformation: "Orchard collection point",
            contractAllocation: allocation,
            harvestRecordId: harvestRecord.Id,
            harvestRecord: harvestRecord);

        Assert.That(mismatchedResult.IsFailure, Is.True);
        Assert.That(mismatchedResult.Error, Is.EqualTo(DeliveryLotErrors.HarvestRecordMismatch));
    }

    [Test]
    public void DeliveryLot_Create_SupplementaryRequestSpecified_Mismatched_ShouldFailSupplementaryRequestMismatch()
    {
        var (zone, season, contract, contractItem, requestItem, _) = CreateFullContext(_orchardId);
        // Supplementary request belonging to another orchard
        var otherOrchardId = Guid.NewGuid();
        var suppRequest = SupplementaryRequest.Create(
            contractItem.Id,
            otherOrchardId,
            50m,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 25),
            acceptedQuantitySoFar: 0m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery").Value;

        var result = DeliveryLot.Create(
            "LOT-SUPP-MISMATCH",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            50m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: null,
            supplementaryRequestId: suppRequest.Id,
            supplementaryRequest: suppRequest);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(DeliveryLotErrors.SupplementaryRequestMismatch));
    }

    [Test]
    public void DeliveryLot_Create_NeitherAllocationNorSupplementary_ShouldFailOrchardNotEligibleForDelivery()
    {
        var (zone, season, contract, contractItem, requestItem, _) = CreateFullContext(_orchardId);

        var result = DeliveryLot.Create(
            "LOT-NO-ELIGIBILITY",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            50m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: null,
            supplementaryRequestId: null,
            supplementaryRequest: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(DeliveryLotErrors.OrchardNotEligibleForDelivery));
    }

    [Test]
    public void DeliveryLot_Inspect_RejectedQuantityPositiveWithoutReason_ShouldFailRejectionReasonRequired()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-REJ-REASON",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation).Value;

        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var inspectResult = lot.Inspect(
            acceptedQuantity: 90m,
            rejectedQuantity: 10m,
            qualityResult: "Phan loai 90/10",
            rejectionReason: "   ",
            disposition: new RejectionDisposition(0m, 10m, 0m, null),
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(inspectResult.IsFailure, Is.True);
        Assert.That(inspectResult.Error, Is.EqualTo(DeliveryLotErrors.RejectionReasonRequired));
        Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
    }

    [Test]
    public void DeliveryLot_Create_SupplementaryRequestSpecified_NullOrWrongId_ShouldFailContextResolution()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var suppRequest = SupplementaryRequest.Create(
            contractItem.Id,
            _orchardId,
            50m,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 25),
            acceptedQuantitySoFar: 0m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery").Value;

        // Case A: supplementaryRequestId specified, supplementaryRequest object is null
        var nullReqResult = DeliveryLot.Create(
            "LOT-SUPP-NULL",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            50m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: allocation,
            supplementaryRequestId: Guid.NewGuid(),
            supplementaryRequest: null);

        Assert.That(nullReqResult.IsFailure, Is.True);
        Assert.That(nullReqResult.Error, Is.EqualTo(DeliveryLotErrors.ContextResolutionFailed));

        // Case B: supplementaryRequestId does not match supplementaryRequest.Id
        var wrongIdResult = DeliveryLot.Create(
            "LOT-SUPP-WRONG-ID",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            50m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: allocation,
            supplementaryRequestId: Guid.NewGuid(),
            supplementaryRequest: suppRequest);

        Assert.That(wrongIdResult.IsFailure, Is.True);
        Assert.That(wrongIdResult.Error, Is.EqualTo(DeliveryLotErrors.ContextResolutionFailed));
    }

    [Test]
    public void DeliveryLot_Create_WithoutAllocation_WithValidSupplementaryRequest_ShouldSucceed()
    {
        var (zone, season, contract, contractItem, requestItem, _) = CreateFullContext(_orchardId);
        var suppRequest = SupplementaryRequest.Create(
            contractItem.Id,
            _orchardId,
            50m,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 25),
            acceptedQuantitySoFar: 0m,
            requiredQuantity: 100m,
            responseInformation: "Arrange replacement delivery").Value;

        var result = DeliveryLot.Create(
            "LOT-SUPP-VALID",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            50m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            contractAllocation: null,
            supplementaryRequestId: suppRequest.Id,
            supplementaryRequest: suppRequest);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.SupplementaryRequestId, Is.EqualTo(suppRequest.Id));
            Assert.That(result.Value.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
        });
    }

    [Test]
    public void DeliveryLot_Inspect_QuantitiesExceedFourDecimalPlaces_ShouldFailMassConservationViolation()
    {
        var (zone, season, contract, contractItem, requestItem, allocation) = CreateFullContext(_orchardId);
        var lot = DeliveryLot.Create(
            "LOT-SCALE-CHECK",
            _orchardId,
            requestItem.Id,
            season.Id,
            zone.Id,
            new DateOnly(2026, 11, 20),
            100m,
            DateTimeOffset.UtcNow,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation).Value;

        // Case A: acceptedQuantity has 5 decimal places
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var failAcceptedScale = lot.Inspect(
            acceptedQuantity: 90.12345m,
            rejectedQuantity: 9.87655m,
            qualityResult: "Phan loai",
            rejectionReason: "Khong dat",
            disposition: new RejectionDisposition(0m, 9.87655m, 0m, null),
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(failAcceptedScale.IsFailure, Is.True);
        Assert.That(failAcceptedScale.Error, Is.EqualTo(DeliveryLotErrors.MassConservationViolation));

        // Case B: rejectedQuantity has 5 decimal places
        lot.Receive(lot.DeliveredQuantity, "note", DateTimeOffset.UtcNow, Guid.NewGuid());
        var failRejectedScale = lot.Inspect(
            acceptedQuantity: 90m,
            rejectedQuantity: 10.00001m,
            qualityResult: "Phan loai",
            rejectionReason: "Khong dat",
            disposition: new RejectionDisposition(0m, 10.00001m, 0m, null),
            inspectedAt: DateTimeOffset.UtcNow,
            inspectedBy: Guid.NewGuid());

        Assert.That(failRejectedScale.IsFailure, Is.True);
        Assert.That(failRejectedScale.Error, Is.EqualTo(DeliveryLotErrors.MassConservationViolation));
        Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
    }
}
