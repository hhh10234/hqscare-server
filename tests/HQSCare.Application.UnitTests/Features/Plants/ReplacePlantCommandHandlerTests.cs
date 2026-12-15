using System.Text.RegularExpressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ReplacePlantCommandHandlerTests
{
    private static readonly Regex _versionFormat = new("^[0-9A-F]{64}$");

    // 2026-10-28 17:30 UTC is already 2026-10-29 in Vietnam (UTC+7).
    private static readonly DateTimeOffset _utcNow = new(2026, 10, 28, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly _vietnamToday = new(2026, 10, 29);
    private static readonly DateOnly _oldPlantingDate = new(2026, 1, 10);
    private static readonly DateOnly _newPlantingDate = new(2026, 10, 20);
    private const string _reason = "Old tree removed after storm damage.";
    private const string _rowVersion = "AQIDBAUGBwg=";
    private const string _staleRowVersion = "CAcGBQQDAgE=";

    private FakePlantRepository _plantRepository = null!;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakePlantQueries _plantQueries = null!;
    private FakeChangeHistoryRepository _changeHistoryRepository = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private Guid _varietyId;

    [SetUp]
    public void SetUp()
    {
        _plantRepository = new FakePlantRepository();
        _orchardRepository = new FakeMemberOrchardRepository();
        _plantQueries = new FakePlantQueries();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _timeProvider = new FakeTimeProvider(_utcNow);
        _ownerId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();
        _plantQueries.VarietyStatuses[_varietyId] = MasterDataStatus.Active;
    }

    private ReplacePlantCommandHandler CreateHandler()
    {
        var provider = new TestServiceProvider();
        provider.Register<IPlantRepository>(_plantRepository);
        provider.Register<IMemberOrchardRepository>(_orchardRepository);
        provider.Register<IPlantQueries>(_plantQueries);
        provider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        provider.Register<TimeProvider>(_timeProvider);
        return TestHandlerFactory.Create<ReplacePlantCommandHandler>(provider);
    }

    private Guid SeedPosition(Guid? orchardOwnerId = null, bool orchardInactive = false)
    {
        var positionId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Test Orchard", "Test Address", ownerId: orchardOwnerId ?? _ownerId);
        if (orchardInactive)
        {
            orchard.Deactivate("Cooperative suspended the orchard.");
        }

        _orchardRepository.OrchardsByPlantPositionId[positionId] = orchard;
        return positionId;
    }

    private Plant SeedActivePlant(Guid positionId)
    {
        var plant = Plant.Create(positionId, Guid.NewGuid(), _oldPlantingDate, _vietnamToday).Value;
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!
            .SetValue(plant, Convert.FromBase64String(_rowVersion));
        _plantRepository.Plants.Add(plant);
        return plant;
    }

    private Plant SeedEndedPlant(Guid positionId)
    {
        var plant = SeedActivePlant(positionId);
        plant.EndPlant(PlantLifecycleStatus.Dead, new DateOnly(2026, 10, 1), "Died in drought.", _vietnamToday);
        return plant;
    }

    // currentPlantId has no default so every test states which plant the user saw (null = no active plant).
    private ReplacePlantCommand Command(
        Guid positionId,
        Guid? currentPlantId,
        DateOnly? plantingDate = null,
        string? reason = _reason,
        string? confirmedOpenTasksVersion = null) =>
        new(positionId, currentPlantId, _varietyId, plantingDate ?? _newPlantingDate, reason, confirmedOpenTasksVersion,
            currentPlantId is null ? null : _rowVersion);

    private static PlantOpenTaskResponse OpenTask() =>
        new(Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled, new DateOnly(2026, 11, 2));

    private void AssertNothingChanged(Plant? oldPlant = null)
    {
        Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        if (oldPlant is not null)
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task Handle_WhenPositionHasNoOrchard_ReturnsPlantPositionNotFound()
    {
        var positionId = Guid.NewGuid();

        var result = await CreateHandler().Handle(Command(positionId, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
            AssertNothingChanged();
        });
    }

    [Test]
    public async Task Handle_WhenPositionBelongsToAnotherOwner_ReturnsPlantPositionNotFound()
    {
        var positionId = SeedPosition(orchardOwnerId: Guid.NewGuid());
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(
            Command(positionId, oldPlant.Id) with { RowVersion = _staleRowVersion }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            Assert.That(_plantQueries.CallCount, Is.Zero);
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenOrchardIsInactive_ReturnsOrchardInactive()
    {
        var positionId = SeedPosition(orchardInactive: true);
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(
            Command(positionId, oldPlant.Id) with { RowVersion = _staleRowVersion }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenPositionHasNoPlant_ReturnsNoPlantToReplace()
    {
        var positionId = SeedPosition();

        var result = await CreateHandler().Handle(Command(positionId, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.NoPlantToReplace));
            Assert.That(_plantRepository.Plants, Is.Empty);
            AssertNothingChanged();
        });
    }

    [Test]
    public async Task Handle_WhenPositionHasNoPlantAndCurrentPlantIdSet_ReturnsNoPlantToReplace()
    {
        var positionId = SeedPosition();

        var result = await CreateHandler().Handle(
            Command(positionId, Guid.NewGuid()) with { RowVersion = _staleRowVersion }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.NoPlantToReplace));
            Assert.That(_plantRepository.Plants, Is.Empty);
            AssertNothingChanged();
        });
    }

    [Test]
    public async Task Handle_WhenActivePlantWasReplacedSinceRequest_ReturnsCurrentPlantChanged()
    {
        // Another tab already replaced X with Y; this request still names X.
        var positionId = SeedPosition();
        var plantX = SeedActivePlant(positionId);
        plantX.EndPlant(PlantLifecycleStatus.Removed, _newPlantingDate, "Replaced in another tab.", _vietnamToday);
        var plantY = SeedActivePlant(positionId);
        _plantQueries.OpenTasksByPlantId[plantY.Id] = [OpenTask()];

        var result = await CreateHandler().Handle(
            Command(positionId, plantX.Id) with { RowVersion = _staleRowVersion }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CurrentPlantChanged));
            Assert.That(plantY.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plantX.StatusReason, Is.EqualTo("Replaced in another tab."));
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(2));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
            Assert.That(_plantQueries.CallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_WhenCurrentPlantIdDiffersFromActivePlant_ReturnsCurrentPlantChanged()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(
            Command(positionId, Guid.NewGuid()) with { RowVersion = _staleRowVersion }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CurrentPlantChanged));
            Assert.That(_plantQueries.CallCount, Is.Zero);
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenCurrentPlantIdIsNullButPositionHasActivePlant_ReturnsCurrentPlantChanged()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CurrentPlantChanged));
            Assert.That(_plantQueries.CallCount, Is.Zero);
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenCurrentPlantIdSetButPositionHasOnlyEndedPlants_ReturnsCurrentPlantChanged()
    {
        // The user saw the plant as active, but it was ended (e.g. through UC-039) before this request arrived.
        var positionId = SeedPosition();
        var oldPlant = SeedEndedPlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CurrentPlantChanged));
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Died in drought."));
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPlantVersionIsStaleDespiteConfirmedTasks_ReturnsConflictBeforeTaskLookup()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [OpenTask()];
        var taskVersion = (await _plantQueries.GetOpenTasksSnapshotAsync(oldPlant.Id)).Version;
        var callsBefore = _plantQueries.CallCount;
        var command = Command(positionId, oldPlant.Id, confirmedOpenTasksVersion: taskVersion)
            with { RowVersion = _staleRowVersion };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_plantQueries.CallCount, Is.EqualTo(callsBefore));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenClientVersionMatches_ForwardsDecodedOriginalVersion()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        var command = Command(positionId, oldPlant.Id) with { RowVersion = "  " + _rowVersion + "  " };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_plantRepository.OriginalRowVersions, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(_plantRepository.OriginalRowVersions[0].Plant, Is.SameAs(oldPlant));
            Assert.That(_plantRepository.OriginalRowVersions[0].RowVersion, Is.EqualTo(Convert.FromBase64String(_rowVersion)));
        });
    }

    [Test]
    public async Task Handle_WhenVarietyDoesNotExist_ReturnsVarietyNotFound()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        _plantQueries.VarietyStatuses.Clear();

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenVarietyIsInactive_ReturnsVarietyInactive()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        _plantQueries.VarietyStatuses[_varietyId] = MasterDataStatus.Inactive;

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.Inactive));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenOpenTasksExistAndNotConfirmed_ReturnsOpenTasksNotConfirmedWithTasks()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        var openTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [openTask];

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.OpenTasksNotConfirmedCode));
            var error = (OpenTasksNotConfirmedError)result.Error;
            Assert.That(error.OpenTasks, Is.EqualTo(new[] { openTask }));
            Assert.That(error.OpenTaskCount, Is.EqualTo(1));
            Assert.That(error.OpenTasksVersion, Does.Match(_versionFormat));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenOpenTasksExistAndConfirmed_ReplacesPlant()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        var openTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [openTask];

        var firstResult = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);
        Assert.That(firstResult.IsFailure, Is.True);
        var version = ((OpenTasksNotConfirmedError)firstResult.Error).OpenTasksVersion;

        var result = await CreateHandler().Handle(
            Command(positionId, oldPlant.Id, confirmedOpenTasksVersion: version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task Handle_WhenTaskCreatedAfterWarning_ReturnsOpenTasksNotConfirmedWithNewVersion()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        var warnedTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [warnedTask];

        var firstResult = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);
        Assert.That(firstResult.IsFailure, Is.True);
        var v1 = ((OpenTasksNotConfirmedError)firstResult.Error).OpenTasksVersion;

        var laterTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[oldPlant.Id].Add(laterTask);

        var result = await CreateHandler().Handle(
            Command(positionId, oldPlant.Id, confirmedOpenTasksVersion: v1), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            var error = (OpenTasksNotConfirmedError)result.Error;
            Assert.That(error.OpenTaskCount, Is.EqualTo(2));
            Assert.That(error.OpenTasksVersion, Is.Not.EqualTo(v1));
            Assert.That(error.OpenTasks, Has.Count.EqualTo(2));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenVersionOfAnotherPlantIsSent_ReturnsOpenTasksNotConfirmed()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        var openTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [openTask];

        var otherPlantId = Guid.NewGuid();
        _plantQueries.OpenTasksByPlantId[otherPlantId] = [OpenTask()];
        var otherVersion = (await _plantQueries.GetOpenTasksSnapshotAsync(otherPlantId)).Version;

        var result = await CreateHandler().Handle(
            Command(positionId, oldPlant.Id, confirmedOpenTasksVersion: otherVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            Assert.That(((OpenTasksNotConfirmedError)result.Error).OpenTasks, Is.EqualTo(new[] { openTask }));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenOldPlantIsActive_EndsOldPlantLinksNewPlantAndRecordsTwoHistories()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var newPlant = _plantRepository.Plants.Single(p => p.Id != oldPlant.Id);
        Assert.That(_changeHistoryRepository.Entries, Has.Count.EqualTo(2));
        var statusChange = _changeHistoryRepository.Entries.Single(h => h.EntityId == oldPlant.Id);
        var replacement = _changeHistoryRepository.Entries.Single(h => h.EntityId == newPlant.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(newPlant.Id));

            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(_newPlantingDate));
            Assert.That(oldPlant.StatusReason, Is.EqualTo(_reason));

            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(positionId));
            Assert.That(newPlant.VarietyId, Is.EqualTo(_varietyId));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(_newPlantingDate));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));

            Assert.That(statusChange.EntityType, Is.EqualTo("Plant"));
            Assert.That(statusChange.Action, Is.EqualTo("StatusChange"));
            Assert.That(statusChange.Reason, Is.EqualTo(_reason));
            Assert.That(statusChange.OldValues, Does.Contain("Active").And.Contain("2026-01-10"));
            Assert.That(statusChange.NewValues, Does.Contain("Removed").And.Contain("2026-10-20"));

            Assert.That(replacement.EntityType, Is.EqualTo("Plant"));
            Assert.That(replacement.Action, Is.EqualTo("Create"));
            Assert.That(replacement.Reason, Is.EqualTo(_reason));
            Assert.That(replacement.OldValues, Is.Null);
            Assert.That(replacement.NewValues, Does.Contain(oldPlant.Id.ToString())
                .And.Contain(_varietyId.ToString())
                .And.Contain("2026-10-20"));

            foreach (var history in _changeHistoryRepository.Entries)
            {
                Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
                Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
                Assert.That(history.ChangedAt, Is.EqualTo(_utcNow));
            }
        });
    }

    [Test]
    public async Task Handle_WhenOldPlantAlreadyEnded_AddsNewPlantWithoutChangingOldPlant()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        oldPlant.EndPlant(PlantLifecycleStatus.Dead, new DateOnly(2026, 10, 1), "Died in drought.", _vietnamToday);
        _plantQueries.OpenTasksByPlantId[oldPlant.Id] = [OpenTask()];

        var result = await CreateHandler().Handle(Command(positionId, null, reason: null), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var newPlant = _plantRepository.Plants.Single(p => p.Id != oldPlant.Id);
        Assert.Multiple(() =>
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(new DateOnly(2026, 10, 1)));
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Died in drought."));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));
            Assert.That(_plantQueries.CallCount, Is.Zero);
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            Assert.That(_changeHistoryRepository.Entries, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.Entries[0].EntityId, Is.EqualTo(newPlant.Id));
            Assert.That(_changeHistoryRepository.Entries[0].Action, Is.EqualTo("Create"));
            Assert.That(_changeHistoryRepository.Entries[0].Reason, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WhenReasonMissingForActivePlant_ReturnsStatusReasonRequired()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id, reason: "   "), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenPlantingDateIsVietnamTodayButUtcYesterday_Succeeds()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id, plantingDate: _vietnamToday), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Handle_WhenPlantingDateAfterVietnamToday_ReturnsPlantingDateInFuture()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id, plantingDate: _vietnamToday.AddDays(1)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenPlantingDateBeforeActivePlantPlantingDate_ReturnsStatusEffectiveDateBeforePlantingDate()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);

        var result = await CreateHandler().Handle(Command(positionId, oldPlant.Id, plantingDate: _oldPlantingDate.AddDays(-1)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            AssertNothingChanged(oldPlant);
        });
    }

    [Test]
    public async Task Handle_WhenPlantingDateBeforeEndedPlantEffectiveDate_ReturnsReplacementPlantingDateBeforeOldPlantEffectiveDate()
    {
        var positionId = SeedPosition();
        var oldPlant = SeedActivePlant(positionId);
        oldPlant.EndPlant(PlantLifecycleStatus.Dead, new DateOnly(2026, 10, 1), "Died in drought.", _vietnamToday);

        var result = await CreateHandler().Handle(Command(positionId, null, plantingDate: new DateOnly(2026, 9, 30)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate));
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }
}
