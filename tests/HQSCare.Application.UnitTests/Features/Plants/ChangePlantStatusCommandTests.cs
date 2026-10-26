using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ChangePlantStatusCommandTests
{
    // 10:00 in Vietnam on 2026-10-26.
    private static readonly DateTimeOffset UtcNow = new(2026, 10, 26, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly VietnamToday = new(2026, 10, 26);
    private static readonly DateOnly PlantingDate = new(2026, 1, 1);

    private FakePlantRepository _plantRepository = null!;
    private FakeCareTaskQueries _careTaskQueries = null!;
    private FakeChangeHistoryRepository _changeHistoryRepository = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private Plant _plant = null!;

    [SetUp]
    public void SetUp()
    {
        _plantRepository = new FakePlantRepository();
        _careTaskQueries = new FakeCareTaskQueries();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _timeProvider = new FakeTimeProvider(UtcNow);
        _ownerId = Guid.NewGuid();
        _plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), PlantingDate, VietnamToday).Value;
        _plantRepository.AddOwned(_plant, _ownerId);
    }

    private ChangePlantStatusCommandHandler CreateHandler(Guid currentUserId)
    {
        var provider = new TestServiceProvider();
        provider.Register<IPlantRepository>(_plantRepository);
        provider.Register<ICareTaskQueries>(_careTaskQueries);
        provider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        provider.Register<ICurrentUser>(new FakeCurrentUser(currentUserId));
        provider.Register<TimeProvider>(_timeProvider);
        return TestHandlerFactory.Create<ChangePlantStatusCommandHandler>(provider);
    }

    private ChangePlantStatusCommand Command(
        PlantLifecycleStatus status = PlantLifecycleStatus.Dead,
        DateOnly? effectiveDate = null,
        bool confirmOpenTasks = false) =>
        new(_plant.Id, status, effectiveDate ?? new DateOnly(2026, 10, 20), "  Killed by frost  ", confirmOpenTasks);

    private void AssertPlantUnchanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_plant.StatusEffectiveDate, Is.EqualTo(PlantingDate));
            Assert.That(_plant.StatusReason, Is.Null);
            Assert.That(_changeHistoryRepository.Added, Is.Empty, "No ChangeHistory may be recorded on failure.");
        });
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public async Task Handle_WhenOwnerEndsActivePlant_ChangesStatusAndRecordsHistory(PlantLifecycleStatus status)
    {
        var effectiveDate = new DateOnly(2026, 10, 20);

        var result = await CreateHandler(_ownerId).Handle(Command(status, effectiveDate), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_changeHistoryRepository.Added, Has.Count.EqualTo(1));
        var history = _changeHistoryRepository.Added[0];
        Assert.Multiple(() =>
        {
            Assert.That(_plant.LifecycleStatus, Is.EqualTo(status));
            Assert.That(_plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(_plant.StatusReason, Is.EqualTo("Killed by frost"));

            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.EntityId, Is.EqualTo(_plant.Id));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedFields, Is.EqualTo("LifecycleStatus,StatusEffectiveDate,StatusReason"));
            Assert.That(history.OldValues, Does.Contain("\"LifecycleStatus\":\"Active\""));
            Assert.That(history.OldValues, Does.Contain("\"StatusEffectiveDate\":\"2026-01-01\""));
            Assert.That(history.NewValues, Does.Contain($"\"LifecycleStatus\":\"{status}\""));
            Assert.That(history.NewValues, Does.Contain("\"StatusEffectiveDate\":\"2026-10-20\""));
            Assert.That(history.Reason, Is.EqualTo("Killed by frost"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(UtcNow));
        });
    }

    [Test]
    public async Task Handle_WhenPlantBelongsToAnotherOwner_ReturnsNotFound()
    {
        var result = await CreateHandler(Guid.NewGuid()).Handle(Command(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
        });
        AssertPlantUnchanged();
    }

    [Test]
    public async Task Handle_WhenPlantDoesNotExist_ReturnsNotFound()
    {
        var command = Command() with { PlantId = Guid.NewGuid() };

        var result = await CreateHandler(_ownerId).Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
        });
        AssertPlantUnchanged();
    }

    [Test]
    public async Task Handle_WhenOpenTasksAndNotConfirmed_ReturnsOpenTasksNotConfirmedWithTasks()
    {
        var openTask = new OpenTaskDto(Guid.NewGuid(), "Care", "Scheduled", new DateOnly(2026, 10, 28));
        _careTaskQueries.OpenTasks.Add(openTask);

        var result = await CreateHandler(_ownerId).Handle(Command(confirmOpenTasks: false), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.OpenTasksNotConfirmed.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(result.Error, Is.TypeOf<OpenTasksNotConfirmedError>());
            Assert.That(((OpenTasksNotConfirmedError)result.Error).OpenTasks, Is.EqualTo(new[] { openTask }));
        });
        AssertPlantUnchanged();
    }

    [Test]
    public async Task Handle_WhenOpenTasksAndConfirmed_ChangesStatus()
    {
        _careTaskQueries.OpenTasks.Add(new OpenTaskDto(Guid.NewGuid(), "Corrective", "In Progress", new DateOnly(2026, 10, 25)));

        var result = await CreateHandler(_ownerId).Handle(Command(confirmOpenTasks: true), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(_changeHistoryRepository.Added, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_WhenEffectiveDateBeforePlantingDate_ReturnsStatusDateBeforePlanting()
    {
        var result = await CreateHandler(_ownerId).Handle(
            Command(effectiveDate: PlantingDate.AddDays(-1)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusDateBeforePlanting));
        });
        AssertPlantUnchanged();
    }

    [Test]
    public async Task Handle_WhenPlantAlreadyTerminal_ReturnsCannotChangeTerminalPlant()
    {
        _plant.ChangeStatus(PlantLifecycleStatus.Removed, new DateOnly(2026, 5, 1), "Cut down", VietnamToday);

        var result = await CreateHandler(_ownerId).Handle(Command(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
            Assert.That(_plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(_changeHistoryRepository.Added, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenEffectiveDateIsVietnamTodayAheadOfUtcDay_Succeeds()
    {
        // 17:30 UTC on 2026-10-26 is already 2026-10-27 in Vietnam.
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 10, 26, 17, 30, 0, TimeSpan.Zero));

        var result = await CreateHandler(_ownerId).Handle(
            Command(effectiveDate: new DateOnly(2026, 10, 27)), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }
}
