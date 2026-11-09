using HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class UpdatePlantInformationCommandHandlerTests
{
    private const string _version = "AQIDBAUGBwg=";
    private static readonly DateOnly _today = new(2026, 11, 6);
    private static readonly DateOnly _date = new(2026, 1, 1);
    private FakePlantRepository _plants = null!;
    private FakeMemberOrchardRepository _orchards = null!;
    private FakePlantQueries _queries = null!;
    private FakeChangeHistoryRepository _history = null!;
    private Guid _owner;

    [SetUp]
    public void SetUp()
    {
        _plants = new();
        _orchards = new();
        _queries = new();
        _history = new();
        _owner = Guid.NewGuid();
    }

    private UpdatePlantInformationCommandHandler Handler() => new(_plants, _orchards, _queries, _history,
        new FakeCurrentUser(_owner), new FakeClientIpProvider("::ffff:192.0.2.10"),
        new FakeTimeProvider(new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero)));

    private Plant Seed(Guid? owner = null, bool inactive = false)
    {
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _date, _today, "original").Value;
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!.SetValue(plant, Convert.FromBase64String(_version));
        var orchard = MemberOrchard.Create("ORC-01", "Orchard", "Address", ownerId: owner ?? _owner);
        if (inactive)
        {
            orchard.Deactivate("Suspended.");
        }

        _plants.Plants.Add(plant);
        _orchards.OrchardsByPlantId[plant.Id] = orchard;
        return plant;
    }

    private static UpdatePlantInformationCommand Command(Plant plant, string? notes = "original") =>
        new(plant.Id, plant.VarietyId, plant.PlantingDate, notes, _version);

    [Test]
    public async Task Handle_MissingPlant_ReturnsNotFoundWithoutWrites()
    {
        var result = await Handler().Handle(new(Guid.NewGuid(), Guid.NewGuid(), _date, null, _version), CancellationToken.None);
        Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Handle_ForeignPlant_MasksBeforeStaleVersion()
    {
        var plant = Seed(Guid.NewGuid());
        var result = await Handler().Handle(Command(plant) with { RowVersion = "CAcGBQQDAgE=" }, CancellationToken.None);
        Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
        Assert.That(_plants.OriginalRowVersions, Is.Empty);
    }

    [Test]
    public async Task Handle_InactiveOrchard_RejectsBeforeStaleVersion()
    {
        var plant = Seed(inactive: true);
        var result = await Handler().Handle(Command(plant) with { RowVersion = "CAcGBQQDAgE=" }, CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public async Task Handle_TerminalPlant_RejectsEvenNoOp(PlantLifecycleStatus status)
    {
        var plant = Seed();
        plant.EndPlant(status, _today, "Ended.", _today);
        var result = await Handler().Handle(Command(plant), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Handle_StaleNoOp_ReturnsConcurrencyConflict()
    {
        var plant = Seed();
        var result = await Handler().Handle(Command(plant) with { RowVersion = "CAcGBQQDAgE=" }, CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(_history.Entries, Is.Empty);
        Assert.That(_plants.OriginalRowVersions, Is.Empty);
    }

    [Test]
    public async Task Handle_NormalizedNoOp_LeavesVersionAndHistoryUnchanged()
    {
        var plant = Seed();
        var result = await Handler().Handle(Command(plant, "  original  "), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.RowVersion, Is.EqualTo(_version));
            Assert.That(_history.Entries, Is.Empty);
            Assert.That(_plants.OriginalRowVersions, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_NotesOnlyChange_PreservesInactiveVarietyAndStagesOneCanonicalAudit()
    {
        var plant = Seed();
        _queries.VarietyStatuses[plant.VarietyId] = MasterDataStatus.Inactive;
        var result = await Handler().Handle(Command(plant, "  updated  "), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(plant.Notes, Is.EqualTo("updated"));
            Assert.That(_plants.OriginalRowVersions.Single().RowVersion, Is.EqualTo(Convert.FromBase64String(_version)));
            Assert.That(_history.Entries, Has.Count.EqualTo(1));
            Assert.That(_history.Entries[0].ClientIp, Is.EqualTo("192.0.2.10"));
            Assert.That(_history.Entries[0].ChangedBy, Is.EqualTo(_owner));
            Assert.That(_history.Entries[0].ChangedFields, Is.EqualTo("Notes"));
            Assert.That(_history.Entries[0].Reason, Is.Null);
        });
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!.SetValue(plant, Convert.FromBase64String("CAcGBQQDAgE="));
        Assert.That(result.Value.RowVersion, Is.EqualTo("CAcGBQQDAgE="));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Handle_EmptyNotes_ClearsStoredNotes(string? notes)
    {
        var plant = Seed();
        var result = await Handler().Handle(Command(plant, notes), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(plant.Notes, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_ChangedVarietyMustExistAndBeActive(bool exists)
    {
        var plant = Seed();
        var variety = Guid.NewGuid();
        if (exists)
        {
            _queries.VarietyStatuses[variety] = MasterDataStatus.Inactive;
        }

        var result = await Handler().Handle(Command(plant) with { VarietyId = variety }, CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(exists ? VarietyErrors.Inactive : VarietyErrors.NotFound(variety)));
        Assert.That(_history.Entries, Is.Empty);
        Assert.That(plant.VarietyId, Is.Not.EqualTo(variety));
    }

    [Test]
    public async Task Handle_ActiveChangedVarietyAndDate_StagesDerivedDateInAudit()
    {
        var plant = Seed();
        var variety = Guid.NewGuid();
        _queries.VarietyStatuses[variety] = MasterDataStatus.Active;
        var result = await Handler().Handle(Command(plant) with { VarietyId = variety, PlantingDate = _date.AddDays(1) }, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(plant.StatusEffectiveDate, Is.EqualTo(_date.AddDays(1)));
        Assert.That(_history.Entries.Single().ChangedFields, Is.EqualTo("VarietyId,PlantingDate,StatusEffectiveDate"));
    }

    [Test]
    public async Task Handle_CrossFruitTypeVarietyChange_SucceedsWithoutCascade()
    {
        var plant = Seed();
        var crossFruitVariety = Guid.NewGuid();
        _queries.VarietyStatuses[crossFruitVariety] = MasterDataStatus.Active;

        var result = await Handler().Handle(Command(plant) with { VarietyId = crossFruitVariety }, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(plant.VarietyId, Is.EqualTo(crossFruitVariety));
            Assert.That(_history.Entries.Single().ChangedFields, Is.EqualTo("VarietyId"));
        });
    }

    [TestCase(20, true)]
    [TestCase(15, true)]
    [TestCase(14, false)]
    public async Task Handle_ReplacementPlant_EnforcesPredecessorChronology(int plantingDay, bool succeeds)
    {
        var positionId = Guid.NewGuid();
        var predecessorEffective = new DateOnly(2026, 10, 15);
        var predecessor = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2025, 1, 1), _today).Value;
        predecessor.EndPlant(PlantLifecycleStatus.Removed, predecessorEffective, "Removed", _today);
        var (_, replacement) = Plant.ReplacePlant(predecessor, Guid.NewGuid(), new DateOnly(2026, 10, 18), _today).Value;
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!.SetValue(replacement, Convert.FromBase64String(_version));

        var orchard = MemberOrchard.Create("ORC-01", "Orchard", "Address", ownerId: _owner);
        _plants.Plants.Add(predecessor);
        _plants.Plants.Add(replacement);
        _orchards.OrchardsByPlantId[replacement.Id] = orchard;

        var newPlantingDate = new DateOnly(2026, 10, plantingDay);
        var result = await Handler().Handle(Command(replacement) with { PlantingDate = newPlantingDate }, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
        if (succeeds)
        {
            Assert.That(replacement.PlantingDate, Is.EqualTo(newPlantingDate));
            Assert.That(replacement.StatusEffectiveDate, Is.EqualTo(newPlantingDate));
        }
        else
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate));
            Assert.That(replacement.PlantingDate, Is.EqualTo(new DateOnly(2026, 10, 18)));
        }
    }

    [Test]
    public void Handle_ReplacementPlant_WhenPredecessorNotFound_ThrowsInvalidOperationException()
    {
        var plant = Seed();
        typeof(Plant).GetProperty(nameof(Plant.ReplacesPlantId))!.SetValue(plant, Guid.NewGuid());

        Assert.That(
            async () => await Handler().Handle(Command(plant) with { Notes = "updated" }, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.Contains("The replacement plant has an inconsistent predecessor"));
    }

    [Test]
    public void Handle_ReplacementPlant_WhenPredecessorIsSelf_ThrowsInvalidOperationException()
    {
        var plant = Seed();
        typeof(Plant).GetProperty(nameof(Plant.ReplacesPlantId))!.SetValue(plant, plant.Id);

        Assert.That(
            async () => await Handler().Handle(Command(plant) with { Notes = "updated" }, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.Contains("The replacement plant has an inconsistent predecessor"));
    }

    [Test]
    public void Handle_ReplacementPlant_WhenPredecessorHasDifferentPosition_ThrowsInvalidOperationException()
    {
        var positionId = Guid.NewGuid();
        var predecessor = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2025, 1, 1), _today).Value;
        predecessor.EndPlant(PlantLifecycleStatus.Removed, new DateOnly(2026, 10, 15), "Removed", _today);
        var plant = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2026, 10, 18), _today).Value;
        typeof(Plant).GetProperty(nameof(Plant.ReplacesPlantId))!.SetValue(plant, predecessor.Id);
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!.SetValue(plant, Convert.FromBase64String(_version));

        var orchard = MemberOrchard.Create("ORC-01", "Orchard", "Address", ownerId: _owner);
        _plants.Plants.Add(predecessor);
        _plants.Plants.Add(plant);
        _orchards.OrchardsByPlantId[plant.Id] = orchard;

        Assert.That(
            async () => await Handler().Handle(Command(plant) with { Notes = "updated" }, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.Contains("The replacement plant has an inconsistent predecessor"));
    }

    [Test]
    public void Handle_ReplacementPlant_WhenPredecessorIsNotTerminal_ThrowsInvalidOperationException()
    {
        var positionId = Guid.NewGuid();
        var activePredecessor = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2025, 1, 1), _today).Value;
        var plant = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2026, 10, 18), _today).Value;
        typeof(Plant).GetProperty(nameof(Plant.ReplacesPlantId))!.SetValue(plant, activePredecessor.Id);
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!.SetValue(plant, Convert.FromBase64String(_version));

        var orchard = MemberOrchard.Create("ORC-01", "Orchard", "Address", ownerId: _owner);
        _plants.Plants.Add(activePredecessor);
        _plants.Plants.Add(plant);
        _orchards.OrchardsByPlantId[plant.Id] = orchard;

        Assert.That(
            async () => await Handler().Handle(Command(plant) with { Notes = "updated" }, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.Contains("The replacement plant has an inconsistent predecessor"));
    }
}
