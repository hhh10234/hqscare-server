using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class RecordTaskLaborCostCommandHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset FixedDate = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FixedDay = new(2026, 11, 1);
    private static readonly DateTimeOffset FixedClockNow = new(2026, 11, 11, 3, 0, 0, TimeSpan.Zero);

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeCareTaskRepository _tasks = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private CareTask _task = null!;
    private RecordTaskLaborCostCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _orchards = new FakeMemberOrchardRepository();
        _tasks = new FakeCareTaskRepository();
        _history = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(_owner);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(FixedClockNow);

        _orchard = MemberOrchard.Create("VO-INV-01", "Main Orchard", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(_orchard);

        _task = CreateTask(_orchard.Id, CareTaskStatus.Completed);
        _tasks.Tasks.Add(_task);

        _handler = new RecordTaskLaborCostCommandHandler(
            _orchards,
            _tasks,
            _history,
            _currentUser,
            _clientIpProvider,
            _clock);
    }

    private CareTask CreateTask(Guid orchardId, CareTaskStatus status)
    {
        var polygon = GeometryFactory.CreatePolygon([
            new Coordinate(106, 10),
            new Coordinate(106.1, 10),
            new Coordinate(106.1, 10.1),
            new Coordinate(106, 10.1),
            new Coordinate(106, 10)
        ]);
        var zone = Zone.Create(orchardId, $"Z_{Guid.NewGuid():N}"[..10], "Task Zone", polygon);
        var findingRes = Finding.Create(
            orchardId,
            FixedDay,
            InspectionScope.Zone,
            "Foliage spotting",
            affectedZoneId: zone.Id,
            affectedZone: zone);
        Assert.That(findingRes.IsSuccess, Is.True);
        var finding = findingRes.Value;

        var taskRes = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "Foliage nutrition spray",
            CareTaskTargetScope.Zone,
            FixedDay,
            CareTaskExecutionMethod.Personal,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);
        Assert.That(taskRes.IsSuccess, Is.True);
        var task = taskRes.Value;

        if (status == CareTaskStatus.InProgress)
        {
            var startRes = task.Start(FixedDate.AddDays(1));
            Assert.That(startRes.IsSuccess, Is.True);
        }
        else if (status == CareTaskStatus.Completed)
        {
            var startRes = task.Start(FixedDate.AddDays(1));
            Assert.That(startRes.IsSuccess, Is.True);
            var compRes = task.ReportCompletion(FixedDate.AddDays(2), [Guid.NewGuid()], "Done");
            Assert.That(compRes.IsSuccess, Is.True);
        }
        else if (status == CareTaskStatus.Verified)
        {
            var startRes = task.Start(FixedDate.AddDays(1));
            Assert.That(startRes.IsSuccess, Is.True);
            var compRes = task.ReportCompletion(FixedDate.AddDays(2), [Guid.NewGuid()], "Done");
            Assert.That(compRes.IsSuccess, Is.True);
            var verifyRes = task.Verify(_owner, _owner, FixedDate.AddDays(3));
            Assert.That(verifyRes.IsSuccess, Is.True);
        }
        else if (status == CareTaskStatus.Cancelled)
        {
            var cancelRes = task.Cancel("Cancelled for test", FixedDate.AddDays(1));
            Assert.That(cancelRes.IsSuccess, Is.True);
        }

        return WithVersion(task, DefaultRowVersion);
    }

    private static CareTask WithVersion(CareTask task, byte[]? version = null)
    {
        typeof(CareTask).GetProperty(nameof(CareTask.RowVersion), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(task, (version ?? DefaultRowVersion).ToArray());
        return task;
    }

    private RecordTaskLaborCostCommand CreateCommand(
        Guid? orchardId = null,
        Guid? taskId = null,
        decimal? totalLaborCost = 350000m,
        string? note = null,
        string? reason = null,
        byte[]? rowVersion = null) =>
        new(
            orchardId ?? _orchard.Id,
            taskId ?? _task.Id,
            totalLaborCost,
            note,
            reason,
            rowVersion ?? DefaultRowVersion.ToArray());

    private void AssertNothingWritten(CareTask task, decimal? expectedAmount, string? expectedNote)
    {
        Assert.Multiple(() =>
        {
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(task.TotalLaborCost, Is.EqualTo(expectedAmount));
            Assert.That(task.LaborCostNote, Is.EqualTo(expectedNote));
        });
    }

    [Test]
    public async Task Handle_OrchardMissing_ReturnsOrchardNotFound()
    {
        var unknownOrchardId = Guid.NewGuid();
        var command = CreateCommand(orchardId: unknownOrchardId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(unknownOrchardId)));
            Assert.That(_tasks.GetForUpdateCallCount, Is.EqualTo(0));
            AssertNothingWritten(_task, null, null);
        });
    }

    [Test]
    public async Task Handle_OrchardOfAnotherOwner_ReturnsOrchardNotFound()
    {
        var foreignOwner = Guid.NewGuid();
        var otherOrchard = MemberOrchard.Create("VO-INV-02", "Other Orchard", "Tien Giang", ownerId: foreignOwner);
        _orchards.Orchards.Add(otherOrchard);
        var command = CreateCommand(orchardId: otherOrchard.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(otherOrchard.Id)));
            Assert.That(_tasks.GetForUpdateCallCount, Is.EqualTo(0));
            AssertNothingWritten(_task, null, null);
        });
    }

    [Test]
    public async Task Handle_TaskMissing_ReturnsTaskNotFound()
    {
        var unknownTaskId = Guid.NewGuid();
        var command = CreateCommand(taskId: unknownTaskId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(unknownTaskId)));
            AssertNothingWritten(_task, null, null);
        });
    }

    [Test]
    public async Task Handle_TaskOfAnotherOrchard_ReturnsTaskNotFound()
    {
        var secondOrchard = MemberOrchard.Create("VO-INV-02", "Second Orchard", "Dong Thap", ownerId: _owner);
        _orchards.Orchards.Add(secondOrchard);
        var taskInSecondOrchard = CreateTask(secondOrchard.Id, CareTaskStatus.Completed);
        _tasks.Tasks.Add(taskInSecondOrchard);

        var command = CreateCommand(orchardId: _orchard.Id, taskId: taskInSecondOrchard.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(taskInSecondOrchard.Id)));
            AssertNothingWritten(taskInSecondOrchard, null, null);
        });
    }

    [Test]
    public async Task Handle_StaleRowVersion_ReturnsConcurrencyConflict()
    {
        var command = CreateCommand(rowVersion: StaleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            AssertNothingWritten(_task, null, null);
        });
    }

    [Test]
    public async Task Handle_TaskNotExecuted_ReturnsLaborCostNotAllowed()
    {
        var scheduledTask = CreateTask(_orchard.Id, CareTaskStatus.Scheduled);
        _tasks.Tasks.Add(scheduledTask);
        var command = CreateCommand(taskId: scheduledTask.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostNotAllowed));
            AssertNothingWritten(scheduledTask, null, null);
        });
    }

    [Test]
    public async Task Handle_CorrectionWithoutReason_ReturnsReasonRequired()
    {
        Assert.That(_task.RecordLaborCost(500000m, "Initial note", null).IsSuccess, Is.True);
        var command = CreateCommand(taskId: _task.Id, totalLaborCost: 600000m, note: "Updated note", reason: null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostCorrectionReasonRequired));
            AssertNothingWritten(_task, 500000m, "Initial note");
        });
    }

    [Test]
    public async Task Handle_UnchangedCorrection_ReturnsUnchanged()
    {
        Assert.That(_task.RecordLaborCost(500000m, "Same note", null).IsSuccess, Is.True);
        var command = CreateCommand(taskId: _task.Id, totalLaborCost: 500000m, note: "Same note", reason: "Valid reason");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostUnchanged));
            AssertNothingWritten(_task, 500000m, "Same note");
        });
    }

    [Test]
    public async Task Handle_FirstRecord_SetsCostAndWritesHistoryWithNullOldValues()
    {
        var command = CreateCommand(
            taskId: _task.Id,
            totalLaborCost: 350000m,
            note: " Two workers ",
            reason: "ignored");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_task.TotalLaborCost, Is.EqualTo(350000m));
            Assert.That(_task.LaborCostNote, Is.EqualTo("Two workers"));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("CareTask"));
            Assert.That(history.EntityId, Is.EqualTo(_task.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("TotalLaborCost,LaborCostNote"));
            Assert.That(history.Reason, Is.Null);

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty("TotalLaborCost").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(oldDoc.RootElement.GetProperty("LaborCostNote").ValueKind, Is.EqualTo(JsonValueKind.Null));

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(350000m));
            Assert.That(newDoc.RootElement.GetProperty("LaborCostNote").GetString(), Is.EqualTo("Two workers"));
        });
    }

    [Test]
    public async Task Handle_Correction_WritesHistoryWithPreviousValuesAndReason()
    {
        Assert.That(_task.RecordLaborCost(500000m, "Crew A", null).IsSuccess, Is.True);
        var command = CreateCommand(
            taskId: _task.Id,
            totalLaborCost: 650000m,
            note: "Crew B",
            reason: "  One more worker  ");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_task.TotalLaborCost, Is.EqualTo(650000m));
            Assert.That(_task.LaborCostNote, Is.EqualTo("Crew B"));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories[0];
            Assert.That(history.Reason, Is.EqualTo("One more worker"));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(500000m));
            Assert.That(oldDoc.RootElement.GetProperty("LaborCostNote").GetString(), Is.EqualTo("Crew A"));

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(650000m));
            Assert.That(newDoc.RootElement.GetProperty("LaborCostNote").GetString(), Is.EqualTo("Crew B"));
        });
    }

    [Test]
    public async Task Handle_History_UsesCurrentUserServerClockAndClientIp()
    {
        var command = CreateCommand(taskId: _task.Id, totalLaborCost: 400000m, note: "Note");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
            var history = _history.Histories[0];

            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(FixedClockNow));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(history.OldValues, Does.Not.Contain("192.168.1.100"));
            Assert.That(history.NewValues, Does.Not.Contain("192.168.1.100"));
        });
    }

    [Test]
    public async Task Handle_PassesClientRowVersionAndCancellationTokenToRepository()
    {
        byte[] expectedVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        WithVersion(_task, expectedVersion);
        var command = CreateCommand(taskId: _task.Id, rowVersion: expectedVersion);

        using var cts = new CancellationTokenSource();
        var token = cts.Token;

        var result = await _handler.Handle(command, token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_tasks.LastOriginalRowVersion, Is.EqualTo(expectedVersion));
            Assert.That(_tasks.LastCancellationToken, Is.EqualTo(token));
        });
    }

    private sealed class FakeCareTaskRepository : ICareTaskRepository
    {
        public List<CareTask> Tasks { get; } = [];
        public int GetForUpdateCallCount { get; private set; }
        public byte[]? LastOriginalRowVersion { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            GetForUpdateCallCount++;
            LastOriginalRowVersion = originalRowVersion;
            LastCancellationToken = ct;
            return Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));
        }

        public Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            return Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));
        }

        public Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
        {
            return GetByIdAsync(id, ct);
        }

        public Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default)
        {
            return Task.FromResult(false);
        }

        public Task AddAsync(CareTask careTask, CancellationToken ct = default)
        {
            Tasks.Add(careTask);
            return Task.CompletedTask;
        }
    }
}
