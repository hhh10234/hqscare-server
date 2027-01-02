using System.Text.Json;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class MemberOrchardUpdateCommandTests
{
    private static readonly string[] _expectedChangedFields =
        ["OrchardName", "Address", "ApproximateArea", "ContactInformation"];

    private FakeMemberOrchardRepository _repository = null!;
    private RecordingHistoryRepository _history = null!;
    private FakeTimeProvider _clock = null!;
    private MemberOrchard _orchard = null!;
    private Guid _actorId;
    private UpdateMemberOrchardInformationCommandHandler _informationHandler = null!;
    private UpdateMemberOrchardStatusCommandHandler _statusHandler = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeMemberOrchardRepository();
        _history = new RecordingHistoryRepository();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 27, 10, 0, 0, TimeSpan.Zero));
        _actorId = Guid.NewGuid();
        _orchard = MemberOrchard.Create("Original", "Address", 100m, "Contact");
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(_orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        _repository.Orchards.Add(_orchard);
        var currentUser = new FakeCurrentUser(_actorId);
        _informationHandler = new(_repository, _history, currentUser, _clock);
        _statusHandler = new(_repository, _history, currentUser, _clock);
    }

    private UpdateMemberOrchardInformationCommand InformationCommand(Guid? id = null) =>
        new(id ?? _orchard.Id, " Updated ", " New Address ", 200.1234m, " ",
            _orchard.RowVersion.ToArray());

    [Test]
    public async Task Information_WhenBoundaryModificationRequested_ReturnsForbiddenWithoutChanges()
    {
        var result = await _informationHandler.Handle(
            InformationCommand() with { BoundaryModificationRequested = true }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(OrchardErrors.BoundaryModificationForbidden));
            Assert.That(_orchard.OrchardName, Is.EqualTo("Original"));
            Assert.That(_orchard.Address, Is.EqualTo("Address"));
            Assert.That(_orchard.ApproximateArea, Is.EqualTo(100m));
            Assert.That(_orchard.ContactInformation, Is.EqualTo("Contact"));
            Assert.That(_history.Entries, Is.Empty);
            Assert.That(_repository.LastOriginalRowVersion, Is.Null);
        });
    }

    [Test]
    public async Task Information_WhenValid_UpdatesAllowedFieldsAndRecordsActualChanges()
    {
        var command = InformationCommand();

        var result = await _informationHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(_orchard.OrchardName, Is.EqualTo("Updated"));
            Assert.That(_orchard.Address, Is.EqualTo("New Address"));
            Assert.That(_orchard.ApproximateArea, Is.EqualTo(200.1234m));
            Assert.That(_orchard.ContactInformation, Is.Null);
            Assert.That(_orchard.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(_orchard.OwnerId, Is.Null);
            Assert.That(_orchard.Boundary, Is.Null);
            Assert.That(_repository.LastOriginalRowVersion, Is.EqualTo(command.RowVersion));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields!.Split(','),
                Is.EquivalentTo(_expectedChangedFields));
            Assert.That(history.ChangedBy, Is.EqualTo(_actorId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.EntityId, Is.EqualTo(_orchard.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(MemberOrchard)));
            Assert.That(before.RootElement.GetProperty("OrchardName").GetString(), Is.EqualTo("Original"));
            Assert.That(after.RootElement.GetProperty("OrchardName").GetString(), Is.EqualTo("Updated"));
        });
    }

    [Test]
    public async Task Information_WhenNameAlreadyUsed_UpdatesNameAndRecordsHistory()
    {
        _repository.Orchards.Add(MemberOrchard.Create("Other Orchard", "Address"));
        var result = await _informationHandler.Handle(
            InformationCommand() with { OrchardName = " Other Orchard " }, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_orchard.OrchardName, Is.EqualTo("Other Orchard"));
        Assert.That(_history.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Information_WhenOnlyNameChanges_RecordsOnlyName()
    {
        var command = InformationCommand() with
        {
            Address = " Address ",
            ApproximateArea = 100m,
            ContactInformation = "Contact"
        };
        var result = await _informationHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_history.Entries.Single().ChangedFields, Is.EqualTo("OrchardName"));
    }

    [Test]
    public async Task Information_WhenNormalizedValuesUnchanged_DoesNotAddHistory()
    {
        var command = InformationCommand() with
        {
            OrchardName = " Original ",
            Address = "Address",
            ApproximateArea = 100m,
            ContactInformation = "Contact"
        };

        var result = await _informationHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Information_WhenNotFound_Returns404WithoutHistory()
    {
        var id = Guid.NewGuid();
        var result = await _informationHandler.Handle(InformationCommand(id), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(id)));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Information_WhenVersionStale_DoesNotChangeEntityOrHistory()
    {
        var command = InformationCommand() with { RowVersion = new byte[8] };

        var result = await _informationHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(_orchard.OrchardName, Is.EqualTo("Original"));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenValid_RecordsDeactivationReasonAndOptionalActivationReason(bool active)
    {
        if (active)
        {
            Assert.That(_orchard.Deactivate("Maintenance").IsSuccess, Is.True);
        }
        var originalStatus = _orchard.Status;
        var command = new UpdateMemberOrchardStatusCommand(
            _orchard.Id, active, _orchard.RowVersion, active ? null : " Maintenance ");

        var result = await _statusHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        using var oldValues = JsonDocument.Parse(history.OldValues!);
        using var newValues = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(_orchard.Status, Is.EqualTo(active ? OrchardStatus.Active : OrchardStatus.Inactive));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedFields, Is.EqualTo("Status"));
            Assert.That(history.Reason, Is.EqualTo(active ? null : "Maintenance"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actorId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(oldValues.RootElement.GetProperty("Status").GetString(), Is.EqualTo(originalStatus.ToString()));
            Assert.That(newValues.RootElement.GetProperty("Status").GetString(), Is.EqualTo(_orchard.Status.ToString()));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenAlreadyInRequestedState_ReturnsConflictWithoutHistory(bool active)
    {
        if (!active)
        {
            Assert.That(_orchard.Deactivate("Maintenance").IsSuccess, Is.True);
        }
        var command = new UpdateMemberOrchardStatusCommand(
            _orchard.Id, active, _orchard.RowVersion, "Maintenance");

        var result = await _statusHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(active ? MemberOrchardErrors.AlreadyActive : MemberOrchardErrors.AlreadyInactive));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Status_WhenNotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var result = await _statusHandler.Handle(
            new UpdateMemberOrchardStatusCommand(id, false, _orchard.RowVersion), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(id)));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Status_WhenDeactivatingWithoutReason_DoesNotMutateOrRecordHistory(string? reason)
    {
        var result = await _statusHandler.Handle(
            new UpdateMemberOrchardStatusCommand(_orchard.Id, false, _orchard.RowVersion, reason),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.ReasonRequired));
        Assert.That(_orchard.Status, Is.EqualTo(OrchardStatus.Active));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Status_WhenActivatingWithReason_RecordsTrimmedOptionalReason()
    {
        Assert.That(_orchard.Deactivate("Maintenance").IsSuccess, Is.True);

        var result = await _statusHandler.Handle(
            new UpdateMemberOrchardStatusCommand(_orchard.Id, true, _orchard.RowVersion, " Reopened "),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_history.Entries.Single().Reason, Is.EqualTo("Reopened"));
    }

    [Test]
    public async Task Status_WhenVersionStale_LeavesStatusAndHistoryUnchanged()
    {
        var result = await _statusHandler.Handle(
            new UpdateMemberOrchardStatusCommand(_orchard.Id, false, new byte[8]), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(_orchard.Status, Is.EqualTo(OrchardStatus.Active));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public void Commands_WhenCancelled_DoNotMutateOrRecordHistory()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(
            async () => await _informationHandler.Handle(InformationCommand(), source.Token));
        Assert.ThrowsAsync<OperationCanceledException>(
            async () => await _statusHandler.Handle(
                new UpdateMemberOrchardStatusCommand(_orchard.Id, false, _orchard.RowVersion), source.Token));
        Assert.That(_orchard.OrchardName, Is.EqualTo("Original"));
        Assert.That(_orchard.Status, Is.EqualTo(OrchardStatus.Active));
        Assert.That(_history.Entries, Is.Empty);
    }

    private sealed class RecordingHistoryRepository : IChangeHistoryRepository
    {
        public List<ChangeHistory> Entries { get; } = [];

        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Entries.Add(history);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Entries.AddRange(histories);
            return Task.CompletedTask;
        }
    }
}

[TestFixture]
public class GetMemberOrchardByIdQueryTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_ReturnsDetailOrNotFound(bool exists)
    {
        var id = Guid.NewGuid();
        var dto = new MemberOrchardDetailResponse(
            id, "Name", "Address", null, null, OrchardStatus.Active, new byte[8]);
        var handler = new GetMemberOrchardByIdQueryHandler(new StubQueries(exists ? dto : null));

        var result = await handler.Handle(new GetMemberOrchardByIdQuery(id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.EqualTo(exists));
        if (result.IsFailure)
        {
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(id)));
        }
        else
        {
            Assert.That(result.Value, Is.EqualTo(dto));
        }
    }

    private sealed class StubQueries(MemberOrchardDetailResponse? detail) : IMemberOrchardQueries
    {
        public Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
            Guid ownerId, int pageNumber, int pageSize, string? searchTerm,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
            int pageNumber, int pageSize, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(detail?.Id == id ? detail : null);
        }
    }
}
