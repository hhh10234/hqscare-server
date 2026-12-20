using System.Text.RegularExpressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ChangePlantStatusCommandHandlerTests
{
    private static readonly Regex _versionFormat = new("^[0-9A-F]{64}$");
    private const string _rowVersion = "AQIDBAUGBwg=";
    private const string _staleRowVersion = "CAcGBQQDAgE=";

    // 2026-10-28 17:30 UTC is already 2026-10-29 in Vietnam (UTC+7).
    private static readonly DateTimeOffset _utcNow = new(2026, 10, 28, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly _vietnamToday = new(2026, 10, 29);
    private static readonly DateOnly _plantingDate = new(2026, 1, 10);

    private FakePlantRepository _plantRepository = null!;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakePlantQueries _plantQueries = null!;
    private FakeChangeHistoryRepository _changeHistoryRepository = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;

    [SetUp]
    public void SetUp()
    {
        _plantRepository = new FakePlantRepository();
        _orchardRepository = new FakeMemberOrchardRepository();
        _plantQueries = new FakePlantQueries();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _timeProvider = new FakeTimeProvider(_utcNow);
        _ownerId = Guid.NewGuid();
    }

    private ChangePlantStatusCommandHandler CreateHandler(Guid? currentUserId = null)
    {
        var provider = new TestServiceProvider();
        provider.Register<IPlantRepository>(_plantRepository);
        provider.Register<IMemberOrchardRepository>(_orchardRepository);
        provider.Register<IPlantQueries>(_plantQueries);
        provider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        provider.Register<ICurrentUser>(new FakeCurrentUser(currentUserId ?? _ownerId));
        provider.Register<TimeProvider>(_timeProvider);
        return TestHandlerFactory.Create<ChangePlantStatusCommandHandler>(provider);
    }

    private Plant SeedPlant(Guid? orchardOwnerId = null, bool orchardInactive = false)
    {
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _plantingDate, _vietnamToday).Value;
        typeof(Plant).GetProperty(nameof(Plant.RowVersion))!
            .SetValue(plant, Convert.FromBase64String(_rowVersion));
        var orchard = MemberOrchard.Create("Test Orchard", "Test Address", ownerId: orchardOwnerId ?? _ownerId);
        if (orchardInactive)
        {
            orchard.Deactivate("Cooperative suspended the orchard.");
        }

        _plantRepository.Plants.Add(plant);
        _orchardRepository.OrchardsByPlantId[plant.Id] = orchard;
        return plant;
    }

    private static ChangePlantStatusCommand Command(
        Guid plantId,
        PlantLifecycleStatus newStatus = PlantLifecycleStatus.Dead,
        DateOnly? effectiveDate = null,
        string? confirmedOpenTasksVersion = null,
        string? rowVersion = _rowVersion) =>
        new(plantId, newStatus, effectiveDate ?? new DateOnly(2026, 10, 20), "Tree died after flooding.", confirmedOpenTasksVersion, rowVersion);

    private static PlantOpenTaskResponse OpenTask() =>
        new(Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled, new DateOnly(2026, 11, 2));

    [Test]
    public async Task Handle_WhenPlantDoesNotExist_ReturnsPlantNotFound()
    {
        var plantId = Guid.NewGuid();

        var result = await CreateHandler().Handle(Command(plantId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPlantBelongsToAnotherOwner_ReturnsPlantNotFound()
    {
        var plant = SeedPlant(orchardOwnerId: Guid.NewGuid());

        var result = await CreateHandler().Handle(Command(plant.Id, rowVersion: _staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
            Assert.That(_plantQueries.CallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_WhenOrchardIsInactive_ReturnsOrchardInactive()
    {
        var plant = SeedPlant(orchardInactive: true);

        var result = await CreateHandler().Handle(Command(plant.Id, rowVersion: _staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPlantIsAlreadyTerminal_ReturnsCannotChangeTerminalPlant()
    {
        var plant = SeedPlant();
        plant.EndPlant(PlantLifecycleStatus.Removed, new DateOnly(2026, 10, 1), "Removed earlier.", _vietnamToday);

        var result = await CreateHandler().Handle(Command(plant.Id, rowVersion: _staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(_plantQueries.CallCount, Is.Zero);
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPlantVersionIsStaleDespiteConfirmedTasks_ReturnsConflictBeforeTaskLookup()
    {
        var plant = SeedPlant();
        _plantQueries.OpenTasksByPlantId[plant.Id] = [OpenTask()];
        var taskVersion = (await _plantQueries.GetOpenTasksSnapshotAsync(plant.Id)).Version;
        var callsBefore = _plantQueries.CallCount;

        var result = await CreateHandler().Handle(
            Command(plant.Id, confirmedOpenTasksVersion: taskVersion, rowVersion: _staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_plantQueries.CallCount, Is.EqualTo(callsBefore));
            Assert.That(_plantRepository.OriginalRowVersions, Is.Empty);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenClientVersionMatches_ForwardsDecodedOriginalVersion()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(
            Command(plant.Id, rowVersion: "  " + _rowVersion + "  "), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_plantRepository.OriginalRowVersions, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(_plantRepository.OriginalRowVersions[0].Plant, Is.SameAs(plant));
            Assert.That(_plantRepository.OriginalRowVersions[0].RowVersion, Is.EqualTo(Convert.FromBase64String(_rowVersion)));
        });
    }

    [Test]
    public async Task Handle_WhenOpenTasksExistAndNotConfirmed_ReturnsOpenTasksNotConfirmedWithTasks()
    {
        var plant = SeedPlant();
        var openTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[plant.Id] = [openTask];

        var result = await CreateHandler().Handle(Command(plant.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.OpenTasksNotConfirmedCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            var error = (OpenTasksNotConfirmedError)result.Error;
            Assert.That(error.OpenTasks, Is.EqualTo(new[] { openTask }));
            Assert.That(error.OpenTaskCount, Is.EqualTo(1));
            Assert.That(error.OpenTasksVersion, Does.Match(_versionFormat));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenConfirmedVersionMatches_EndsPlant()
    {
        var plant = SeedPlant();
        var openTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[plant.Id] = [openTask];

        var firstResult = await CreateHandler().Handle(Command(plant.Id), CancellationToken.None);
        Assert.That(firstResult.IsFailure, Is.True);
        var version = ((OpenTasksNotConfirmedError)firstResult.Error).OpenTasksVersion;

        var result = await CreateHandler().Handle(Command(plant.Id, confirmedOpenTasksVersion: version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(_changeHistoryRepository.Entries, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_WhenTaskCreatedAfterWarning_ReturnsOpenTasksNotConfirmedWithNewVersion()
    {
        var plant = SeedPlant();
        var warnedTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[plant.Id] = [warnedTask];

        var firstResult = await CreateHandler().Handle(Command(plant.Id), CancellationToken.None);
        Assert.That(firstResult.IsFailure, Is.True);
        var v1 = ((OpenTasksNotConfirmedError)firstResult.Error).OpenTasksVersion;

        var laterTask = OpenTask();
        _plantQueries.OpenTasksByPlantId[plant.Id].Add(laterTask);

        var result = await CreateHandler().Handle(Command(plant.Id, confirmedOpenTasksVersion: v1), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            var error = (OpenTasksNotConfirmedError)result.Error;
            Assert.That(error.OpenTaskCount, Is.EqualTo(2));
            Assert.That(error.OpenTasksVersion, Is.Not.EqualTo(v1));
            Assert.That(error.OpenTasks, Has.Count.EqualTo(2));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenVersionSentButNoOpenTasks_EndsPlant()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(
            Command(plant.Id, confirmedOpenTasksVersion: new string('A', 64)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        });
    }

    [Test]
    public async Task Handle_WhenNoOpenTasks_EndsPlantAsDeadAndRecordsChangeHistory()
    {
        var plant = SeedPlant();
        var effectiveDate = new DateOnly(2026, 10, 20);

        var result = await CreateHandler().Handle(Command(plant.Id, effectiveDate: effectiveDate), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_changeHistoryRepository.Entries, Has.Count.EqualTo(1));
        var history = _changeHistoryRepository.Entries[0];
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Tree died after flooding."));
            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.EntityId, Is.EqualTo(plant.Id));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.Reason, Is.EqualTo("Tree died after flooding."));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_utcNow));
            Assert.That(history.OldValues, Does.Contain("Active").And.Contain("2026-01-10"));
            Assert.That(history.NewValues, Does.Contain("Dead").And.Contain("2026-10-20"));
        });
    }

    [Test]
    public async Task Handle_WhenNewStatusIsRemoved_EndsPlantAsRemoved()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(Command(plant.Id, PlantLifecycleStatus.Removed), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
        });
    }

    [Test]
    public async Task Handle_WhenEffectiveDateBeforePlantingDate_ReturnsStatusEffectiveDateBeforePlantingDate()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(
            Command(plant.Id, effectiveDate: _plantingDate.AddDays(-1)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenEffectiveDateIsVietnamTodayButUtcYesterday_Succeeds()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(Command(plant.Id, effectiveDate: _vietnamToday), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(_vietnamToday));
        });
    }

    [Test]
    public async Task Handle_WhenEffectiveDateAfterVietnamToday_ReturnsStatusEffectiveDateInFuture()
    {
        var plant = SeedPlant();

        var result = await CreateHandler().Handle(
            Command(plant.Id, effectiveDate: _vietnamToday.AddDays(1)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_changeHistoryRepository.Entries, Is.Empty);
        });
    }
}
