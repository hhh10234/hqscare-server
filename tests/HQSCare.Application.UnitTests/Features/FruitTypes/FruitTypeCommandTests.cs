using System.Text.Json;
#if NAME_KEY_DROP
using HQSCare.Application.Common.Interfaces;
#endif
#if !NAME_KEY_DROP
using HQSCare.Application.Features.FruitTypes;
#endif
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.FruitTypes;

[TestFixture]
public class FruitTypeCommandTests
{
    private FakeFruitTypeRepository _repository = null!;
    private RecordingHistoryRepository _history = null!;
    private FakeTimeProvider _clock = null!;
    private Guid _actor;
    private FruitType _existing = null!;
    private CreateFruitTypeCommandHandler _create = null!;
    private CreateFruitTypeByNameCommandHandler _createByName = null!;
    private UpdateFruitTypeCommandHandler _update = null!;
    private UpdateFruitTypeStatusCommandHandler _status = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeFruitTypeRepository();
        _history = new RecordingHistoryRepository();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 28, 7, 0, 0, TimeSpan.Zero));
        _actor = Guid.NewGuid();
        _existing = FruitType.Create("Existing", "Old description");
        typeof(FruitType).GetProperty(nameof(FruitType.RowVersion))!
            .SetValue(_existing, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        _repository.Seed(_existing, "EXISTING");
        var currentUser = new FakeCurrentUser(_actor);
        _create = new(_repository, _history, currentUser, _clock);
        _createByName = new(_repository, _history, currentUser, _clock);
#if NAME_KEY_DROP
        _update = new(_repository, _history, currentUser, _clock);
#else
        _update = new(_repository, _repository, _history, currentUser, _clock);
#endif
        _status = new(_repository, _history, currentUser, _clock);
    }

#if !NAME_KEY_DROP
    [Test]
    public async Task Create_WhenValid_GeneratesLegacyCodeAndRecordsActorHistory()
    {
        var result = await _create.Handle(new CreateFruitTypeCommand(" Orange ", " "),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var entity = _repository.Items.Single(f => f.Id == result.Value.Id);
        var history = _history.Entries.Single();
        using var payload = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(_repository.Codes[entity.Id], Does.Match("^FRUIT_[0-9A-F]{32}$"));
            Assert.That(payload.RootElement.GetProperty("Code").GetString(), Is.EqualTo(_repository.Codes[entity.Id]));
            Assert.That(_repository.DiscloseCodeOnNameConflict, Is.False);
            Assert.That(entity.Name, Is.EqualTo("Orange"));
            Assert.That(entity.Description, Is.Null);
            Assert.That(entity.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.EntityId, Is.EqualTo(entity.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(FruitType)));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
        });
    }
#endif

#if NAME_KEY_DROP
    [Test]
    public async Task Create_WhenLegacyAdapterIsAbsent_StagesFruitTypeAndCodeFreeAudit()
    {
        var services = new TestServiceProvider()
            .Register<IFruitTypeRepository>(_repository)
            .Register<IChangeHistoryRepository>(_history)
            .Register<ICurrentUser>(new FakeCurrentUser(_actor))
            .Register<TimeProvider>(_clock);
        var handler = TestHandlerFactory.Create<CreateFruitTypeCommandHandler>(services);

        var result = await handler.Handle(new CreateFruitTypeCommand(" Orange ", " "), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var fruit = _repository.Items.Single(item => item.Id != _existing.Id);
        var history = _history.Entries.Single();
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        var saved = snapshot.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(fruit.Id).And.Not.EqualTo(Guid.Empty));
            Assert.That(fruit.Name, Is.EqualTo("Orange"));
            Assert.That(fruit.Description, Is.Null);
            Assert.That(fruit.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(_repository.Codes.ContainsKey(fruit.Id), Is.False);
            Assert.That(history.EntityId, Is.EqualTo(fruit.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(FruitType)));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(saved.TryGetProperty("Code", out _), Is.False);
            Assert.That(saved.GetProperty("Name").GetString(), Is.EqualTo(fruit.Name));
        });
    }
#endif

#if !NAME_KEY_DROP
    [Test]
    public async Task CreateByName_WhenNameIsNew_GeneratesCodeAndRecordsActor()
    {
        var result = await _createByName.Handle(new CreateFruitTypeByNameCommand(" Orange ", null), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var entity = _repository.Items.Single(f => f.Id == result.Value.Id);
        Assert.Multiple(() =>
        {
            Assert.That(entity.Name, Is.EqualTo("Orange"));
            Assert.That(_repository.Codes[entity.Id], Does.Match("^FRUIT_[0-9A-F]{32}$"));
            Assert.That(_repository.DiscloseCodeOnNameConflict, Is.False);
            Assert.That(_history.Entries.Single().ChangedBy, Is.EqualTo(_actor));
        });
    }
#endif

    [Test]
    public async Task CreateByName_WhenInactiveNameIsAlreadyUsed_RejectsWithoutWriting()
    {
        Assert.That(_existing.Retire().IsSuccess, Is.True);
        var result = await _createByName.Handle(new CreateFruitTypeByNameCommand(" Existing ", null), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(FruitTypeErrors.NameAlreadyExistsCode));
            Assert.That(result.Error.Description, Does.Not.Contain("EXISTING"));
            Assert.That(_repository.Items, Has.Count.EqualTo(1));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Create_WhenInactiveNameIsAlreadyUsed_RejectsWithoutWritingOrDisclosingCode()
    {
        Assert.That(_existing.Retire().IsSuccess, Is.True);
        var result = await _create.Handle(new CreateFruitTypeCommand(" Existing ", null), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(FruitTypeErrors.NameAlreadyExistsCode));
            Assert.That(result.Error.Description, Does.Contain("Existing").And.Not.Contain("EXISTING"));
            Assert.That(_repository.Items, Has.Count.EqualTo(1));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_WhenValid_ChangesOnlyNameAndDescriptionWithHistory()
    {
        var result = await _update.Handle(new UpdateFruitTypeCommand(
            _existing.Id, " Updated ", " ", _existing.RowVersion), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(_existing.Name, Is.EqualTo("Updated"));
            Assert.That(_existing.Description, Is.Null);
#if NAME_KEY_DROP
            Assert.That(after.RootElement.TryGetProperty("Code", out _), Is.False);
#else
            Assert.That(_repository.Codes[_existing.Id], Is.EqualTo("EXISTING"));
#endif
            Assert.That(_existing.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("Name,Description"));
            Assert.That(before.RootElement.GetProperty("Name").GetString(), Is.EqualTo("Existing"));
            Assert.That(after.RootElement.GetProperty("Name").GetString(), Is.EqualTo("Updated"));
            Assert.That(_repository.LastVersion, Is.EqualTo(_existing.RowVersion));
        });
    }

    [Test]
    public async Task Update_WhenNameBelongsToSelf_DoesNotTreatItAsDuplicate()
    {
        var result = await _update.Handle(new UpdateFruitTypeCommand(
            _existing.Id, " Existing ", _existing.Description, _existing.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Update_WhenNameBelongsToAnotherType_ReportsWhichType()
    {
        _repository.Seed(FruitType.Create("Other"), "OTHER");
        var result = await _update.Handle(new UpdateFruitTypeCommand(
            _existing.Id, "Other", null, _existing.RowVersion), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(FruitTypeErrors.NameAlreadyExistsCode));
        Assert.That(result.Error.Description, Does.Contain("Other").And.Not.Contain("OTHER"));
        Assert.That(_existing.Name, Is.EqualTo("Existing"));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Update_WhenNotFoundOrStale_LeavesEntityAndHistoryUnchanged(bool missing)
    {
        var result = await _update.Handle(new UpdateFruitTypeCommand(
            missing ? Guid.NewGuid() : _existing.Id, "Updated", null, new byte[8]), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(missing
            ? FruitTypeErrors.NotFoundCode : CommonErrors.ConcurrencyConflict.Code));
        Assert.That(_existing.Name, Is.EqualTo("Existing"));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenValid_TransitionsAndRecordsHistory(bool active)
    {
        if (active)
        {
            Assert.That(_existing.Retire().IsSuccess, Is.True);
        }
        var result = await _status.Handle(
            new UpdateFruitTypeStatusCommand(_existing.Id, active, _existing.RowVersion), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_existing.Status, Is.EqualTo(active ? MasterDataStatus.Active : MasterDataStatus.Inactive));
        var history = _history.Entries.Single();
        Assert.That(history.Action, Is.EqualTo("StatusChange"));
        Assert.That(history.ChangedBy, Is.EqualTo(_actor));
        Assert.That(history.Reason, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenRepeated_ReturnsConflictWithoutHistory(bool active)
    {
        if (!active)
        {
            Assert.That(_existing.Retire().IsSuccess, Is.True);
        }
        var result = await _status.Handle(
            new UpdateFruitTypeStatusCommand(_existing.Id, active, _existing.RowVersion), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(active
            ? FruitTypeErrors.AlreadyActive.Code : FruitTypeErrors.AlreadyInactive.Code));
        Assert.That(_history.Entries, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenNotFoundOrStale_ReturnsFailure(bool missing)
    {
        var result = await _status.Handle(new UpdateFruitTypeStatusCommand(
            missing ? Guid.NewGuid() : _existing.Id, false, new byte[8]), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(missing
            ? FruitTypeErrors.NotFoundCode : CommonErrors.ConcurrencyConflict.Code));
        Assert.That(_existing.Status, Is.EqualTo(MasterDataStatus.Active));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public void Commands_WhenCancelled_DoNotWrite()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _create.Handle(new CreateFruitTypeCommand("New", null), source.Token));
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _update.Handle(new UpdateFruitTypeCommand(
                _existing.Id, "Updated", null, _existing.RowVersion), source.Token));
        Assert.That(_history.Entries, Is.Empty);
        Assert.That(_repository.Items, Has.Count.EqualTo(1));
    }

#if NAME_KEY_DROP
    private sealed class FakeFruitTypeRepository : IFruitTypeRepository
#else
    private sealed class FakeFruitTypeRepository : IFruitTypeRepository, IFruitTypeLegacyCodes
#endif
    {
        public List<FruitType> Items { get; } = [];
        public Dictionary<Guid, string> Codes { get; } = [];
#if !NAME_KEY_DROP
        public bool? DiscloseCodeOnNameConflict { get; private set; }
#endif
        public byte[]? LastVersion { get; private set; }

        public void Seed(FruitType fruitType, string code)
        {
            Items.Add(fruitType);
            Codes.Add(fruitType.Id, code);
        }

#if NAME_KEY_DROP
        public Task<string?> FindConflictingNameAsync(string name, Guid? excludedId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(f => f.Name == name && f.Id != excludedId)?.Name);
        }
#else
        public Task<string?> FindNameByCodeAsync(string code, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(f => Codes[f.Id] == code)?.Name);
        }

        public Task<FruitTypeNameMatch?> FindByNameAsync(string name, Guid? excludedId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var fruitType = Items.FirstOrDefault(f => f.Name == name && f.Id != excludedId);
            return Task.FromResult(fruitType is null ? null : new FruitTypeNameMatch(fruitType.Name, Codes[fruitType.Id]));
        }
#endif

        public Task<FruitType?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            LastVersion = originalRowVersion;
            return Task.FromResult(Items.FirstOrDefault(f => f.Id == id));
        }

        public Task AddAsync(FruitType fruitType, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Items.Add(fruitType);
            return Task.CompletedTask;
        }

#if !NAME_KEY_DROP
        public Task AddAsync(FruitType fruitType, string code, bool discloseCodeOnNameConflict, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Seed(fruitType, code);
            DiscloseCodeOnNameConflict = discloseCodeOnNameConflict;
            return Task.CompletedTask;
        }
#endif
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
