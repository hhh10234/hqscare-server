using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.DeliveryLots;

[TestFixture]
public class CreateDeliveryLotCommandHandlerTests
{
    private static readonly DateOnly _today = new(2026, 12, 5);

    // UC-028 Steps 6 to 9: the lot, its audit row and the notice are staged together, or nothing is.
    [TestCase("valid", null)]
    [TestCase("foreign", "DeliveryLot.NotFound")]
    [TestCase("terms", "DeliveryLot.TermsReconfirmationRequired")]
    [TestCase("variety", "DeliveryLot.CropSeasonVarietyMismatch")]
    [TestCase("above", "DeliveryLot.AllocationExceededConfirmationRequired")]
    [TestCase("harvest", "DeliveryLot.ExceedsHarvestRemaining")]
    [TestCase("decimals", "Common.ValidationFailed")]
    [TestCase("evidence", "DeliveryLot.PhiEvidenceInsufficient")]
    public async Task Handle_ChecksEveryConditionBeforeAnythingIsStaged(string variant, string? code)
    {
        var store = new Store(variant);
        var histories = new FakeChangeHistoryRepository();
        var handler = new CreateDeliveryLotCommandHandler(store, store, histories, new FakeCurrentUser(Guid.NewGuid()), new FakeClientIpProvider("198.51.100.42"),
            new FixedClock(), store);
        var source = store.Source;

        var result = await handler.Handle(new CreateDeliveryLotCommand(source.Zone.MemberOrchardId, "LOT-01", source.SupplyItem.Id, source.Season.Id, source.Zone.Id,
            source.Harvest!.Id, null, _today, variant switch { "above" => 60m, "decimals" => 40.125m, _ => 40m }, "Collection point"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.EqualTo(code is null), result.Error?.Code);
            Assert.That(code is null ? null : result.Error?.Code, Is.EqualTo(code));
            Assert.That(store.Lots.Select(l => l.Status), Is.EqualTo(code is null ? [DeliveryLotStatus.Delivered] : Array.Empty<DeliveryLotStatus>()));
            Assert.That(histories.Histories, Has.Count.EqualTo(code is null ? 1 : 0));
            Assert.That(store.Notices, Is.EqualTo(code is null ? 1 : 0));
        });
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);
    }

    private sealed class Store : IDeliveryMutationContext, IDeliveryLotRepository, IPhiComplianceQueries
    {
        private readonly string _variant;

        public Store(string variant)
        {
            _variant = variant;
            var orchardId = Guid.NewGuid();
            var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
                new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2), new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
            var zone = Zone.Create(orchardId, "Zone 1", polygon);
            var variety = Variety.Create(Guid.NewGuid(), "Cat Hoa Loc");
            var lifecycle = VarietyLifecycle.Create(orchardId, variety.Id, new DateOnly(2026, 1, 1), 1).Value;
            var stage = lifecycle.AddLifecycleStage(10, "Production").Value;
            var seasonal = stage.AddSeasonalStage(10, "Harvest").Value;
            var season = CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id, "Season 2026", new DateOnly(2026, 1, 1),
                baselineLifecycle: lifecycle, zone: zone).Value;
            typeof(CropSeason).GetProperty(nameof(CropSeason.Variety))!.SetValue(season, variety);
            var contract = OutputContract.Create("HD-01", "Buyer", new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)).Value;
            var item = contract.AddItem(variety.FruitTypeId, Guid.NewGuid(), "Grade A", 100m, 35_000m, new DateOnly(2026, 12, 20),
                variant == "variety" ? Guid.NewGuid() : variety.Id).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, "SR-01").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 20), 1m).Value;
            var allocation = ContractAllocation.Create(orchardId, supply.Id, 50m, new DateOnly(2026, 11, 1)).Value;
            var harvest = HarvestRecord.Create(season.Id, zone.Id, Guid.NewGuid(), "KG", _today.AddDays(-1), 100m, season).Value;
            Source = new DeliverySourceContext(season, zone, contract, supply, item, allocation, null, harvest, 0m, 0m, variant == "terms", "KG", variant == "harvest" ? 70m : 0m);
            LockedContractId = contract.Id;
        }

        public DeliverySourceContext Source { get; }
        public Guid? LockedContractId { get; }
        public List<DeliveryLot> Lots { get; } = [];
        public int Notices { get; private set; }

        public void PinLockedContract(Guid contractId) => throw new NotSupportedException();

        public Task<Result<Guid>> ResolveContractAsync(Guid orchardId, Guid supplyItemId, Guid actorId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Result<DeliverySourceContext>> LoadSourceAsync(Guid orchardId, Guid supplyItemId, Guid cropSeasonId, Guid zoneId, Guid? harvestId,
            Guid? supplementaryId, Guid actorId, Guid contractId, CancellationToken ct) =>
            Task.FromResult(_variant == "foreign" ? Result.Failure<DeliverySourceContext>(DeliveryLotErrors.NotFound(Guid.Empty)) : Result.Success(Source));

        public Task StageDeliveryRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
        {
            Notices++;
            return Task.CompletedTask;
        }

        public Task<Result<DeliveryLotEditContext>> LoadLotAsync(Guid deliveryLotId, Guid actorId, CancellationToken ct) => throw new NotSupportedException();

        public Task StageDeliveryChangedRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<DeliveryLot?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<DeliveryLot?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();

        public Task AddAsync(DeliveryLot lot, CancellationToken ct = default)
        {
            Lots.Add(lot);
            return Task.CompletedTask;
        }

        public Task<PhiAssessmentResponse> AssessAsync(Guid cropSeasonId, Guid zoneId, Guid? harvestRecordId, Guid? deliveryLotId, DateOnly? harvestDate, CancellationToken ct) =>
            Task.FromResult(new PhiAssessmentResponse(_variant == "evidence" ? PhiAssessmentStatus.InsufficientEvidence : PhiAssessmentStatus.Compliant, [],
                harvestDate, null, [], _variant != "evidence", _variant != "evidence"));

        public Task<IReadOnlyDictionary<PhiAssessmentTarget, PhiAssessmentResponse>> AssessBatchAsync(IReadOnlyCollection<PhiAssessmentTarget> targets, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<DateOnly?> GetVerifiedEarliestHarvestDateAsync(Guid cropSeasonId, Guid zoneId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<PhiVerifiedLabelBasisResponse>> GetVerifiedLabelBasisAsync(Guid cropSeasonId, Guid zoneId, Guid inputProductId, DateOnly useDate,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<PhiScheduleApplicationContext>> GetVerifiedScheduleApplicationContextsAsync(Guid cropSeasonId, Guid zoneId, Guid varietyId, Guid careActionId,
            Guid inputProductId, decimal plannedQuantity, CancellationToken ct) => throw new NotSupportedException();
    }
}
