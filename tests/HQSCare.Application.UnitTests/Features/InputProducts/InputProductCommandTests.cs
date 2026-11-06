using System.Text.Json;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputProducts;

[TestFixture]
public class InputProductCommandTests
{
    private static readonly byte[] Version = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleVersion = [8, 7, 6, 5, 4, 3, 2, 1];

    private FakeInputProductRepository _repository = null!;
    private RecordingHistoryRepository _history = null!;
    private FakeTimeProvider _clock = null!;
    private Guid _actor;
    private InputProduct _existing = null!;
    private CreateInputProductCommandHandler _create = null!;
    private UpdateInputProductCommandHandler _update = null!;
    private UpdateInputProductStatusCommandHandler _status = null!;
    private DeleteInputProductCommandHandler _delete = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeInputProductRepository();
        _history = new RecordingHistoryRepository();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero));
        _actor = Guid.NewGuid();
        _existing = WithVersion(InputProduct.Create("NPK 16-16-8", "Fertilizer", "Bag 50 kg", "Brand A", "Maker A", "N, P, K"));
        _repository.Items.Add(_existing);
        var currentUser = new FakeCurrentUser(_actor);
        _create = new(_repository, _history, currentUser, _clock);
        _update = new(_repository, _history, currentUser, _clock);
        _status = new(_repository, _history, currentUser, _clock);
        _delete = new(_repository, _history, currentUser, _clock);
    }

    private static InputProduct WithVersion(InputProduct product)
    {
        typeof(InputProduct).GetProperty(nameof(InputProduct.RowVersion))!.SetValue(product, Version.ToArray());
        return product;
    }

    private UpdateInputProductCommand UpdateOf(
        string name = "NPK 16-16-8", string? manufacturer = "Maker A", byte[]? version = null, Guid? id = null) =>
        new(id ?? _existing.Id, name, "Fertilizer", "Bag 25 kg", "Brand A", manufacturer, "N, P, K", version ?? Version);

    [Test]
    public async Task Create_WhenValid_NormalizesValuesAndRecordsActorHistory()
    {
        var result = await _create.Handle(
            new CreateInputProductCommand(" Urea ", " Fertilizer ", " Bag 50 kg ", " ", " Maker B ", null),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var entity = _repository.Items.Single(p => p.Id == result.Value.Id);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(entity.ProductName, Is.EqualTo("Urea"));
            Assert.That(entity.Category, Is.EqualTo("Fertilizer"));
            Assert.That(entity.PurchasePackage, Is.EqualTo("Bag 50 kg"));
            Assert.That(entity.Brand, Is.Null);
            Assert.That(entity.Manufacturer, Is.EqualTo("Maker B"));
            Assert.That(entity.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.EntityType, Is.EqualTo(nameof(InputProduct)));
            Assert.That(history.EntityId, Is.EqualTo(entity.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(JsonDocument.Parse(history.NewValues!).RootElement.GetProperty("ProductName").GetString(),
                Is.EqualTo("Urea"));
        });
    }

    [TestCase(MasterDataStatus.Active)]
    [TestCase(MasterDataStatus.Inactive)]
    public async Task Create_WhenNameAndManufacturerExist_ReportsExistingProductWithoutWriting(MasterDataStatus status)
    {
        if (status == MasterDataStatus.Inactive)
        {
            _existing.Retire();
        }

        var result = await _create.Handle(
            new CreateInputProductCommand(" NPK 16-16-8 ", "Fertilizer", "Bag", null, " Maker A ", null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NameAlreadyExistsCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(result.Error.Description, Does.Contain("Maker A"));
            Assert.That(_repository.Items, Has.Count.EqualTo(1));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Create_WhenBothManufacturersAreMissing_TreatsThemAsTheSameProduct()
    {
        _repository.Items.Add(WithVersion(InputProduct.Create("Lime", "Soil", "Bag", null, null, null)));

        var result = await _create.Handle(
            new CreateInputProductCommand("Lime", "Soil", "Bag", null, "   ", null), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NameAlreadyExistsCode));
    }

    [Test]
    public async Task Create_WhenSameNameHasDifferentManufacturer_Succeeds()
    {
        var result = await _create.Handle(
            new CreateInputProductCommand("NPK 16-16-8", "Fertilizer", "Bag", null, "Maker B", null),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_repository.Items, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Update_WhenValid_ChangesFieldsAndRecordsChangedFields()
    {
        var result = await _update.Handle(UpdateOf(manufacturer: "Maker C"), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_existing.Manufacturer, Is.EqualTo("Maker C"));
            Assert.That(_existing.PurchasePackage, Is.EqualTo("Bag 25 kg"));
            Assert.That(_repository.LastVersion, Is.EqualTo(Version));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("PurchasePackage,Manufacturer"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
        });
    }

    [Test]
    public async Task Update_WhenNothingChanges_SucceedsWithoutHistory()
    {
        var result = await _update.Handle(
            new UpdateInputProductCommand(_existing.Id, "NPK 16-16-8", "Fertilizer", "Bag 50 kg", "Brand A", "Maker A",
                "N, P, K", Version),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Update_WhenNameAndManufacturerBelongToSelf_IsNotADuplicate()
    {
        var result = await _update.Handle(UpdateOf(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Update_WhenNameAndManufacturerBelongToAnotherProduct_ReturnsConflictWithoutHistory()
    {
        _repository.Items.Add(WithVersion(InputProduct.Create("Urea", "Fertilizer", "Bag", null, "Maker A", null)));

        var result = await _update.Handle(UpdateOf(name: "Urea"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NameAlreadyExistsCode));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_WhenProductMissing_ReturnsNotFound()
    {
        var result = await _update.Handle(UpdateOf(id: Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Update_WhenVersionIsStale_ReturnsConcurrencyConflictAndKeepsEntity()
    {
        var result = await _update.Handle(UpdateOf(name: "Changed", version: StaleVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_existing.ProductName, Is.EqualTo("NPK 16-16-8"));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [TestCase(false, MasterDataStatus.Inactive)]
    [TestCase(true, MasterDataStatus.Active)]
    public async Task Status_WhenValid_TransitionsAndRecordsHistory(bool active, MasterDataStatus expected)
    {
        if (active)
        {
            _existing.Retire();
        }

        var result = await _status.Handle(new UpdateInputProductStatusCommand(_existing.Id, active, Version),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_existing.Status, Is.EqualTo(expected));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedFields, Is.EqualTo(nameof(InputProduct.Status)));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
        });
    }

    [TestCase(false, "InputProduct.AlreadyInactive")]
    [TestCase(true, "InputProduct.AlreadyActive")]
    public async Task Status_WhenAlreadyInTargetStatus_ReturnsConflictWithoutHistory(bool active, string code)
    {
        if (!active)
        {
            _existing.Retire();
        }

        var result = await _status.Handle(new UpdateInputProductStatusCommand(_existing.Id, active, Version),
            CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(_history.Entries, Is.Empty);
    }

    [Test]
    public async Task Status_WhenProductMissing_ReturnsNotFound()
    {
        var result = await _status.Handle(new UpdateInputProductStatusCommand(Guid.NewGuid(), false, Version),
            CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
    }

    [Test]
    public async Task Status_WhenVersionIsStale_ReturnsConcurrencyConflict()
    {
        var result = await _status.Handle(new UpdateInputProductStatusCommand(_existing.Id, false, StaleVersion),
            CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(_existing.Status, Is.EqualTo(MasterDataStatus.Active));
    }

    [Test]
    public async Task Delete_WhenNotInUse_RemovesProductAndRecordsSnapshot()
    {
        var result = await _delete.Handle(
            new DeleteInputProductCommand(_existing.Id, Convert.ToBase64String(Version)), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_repository.Removed, Is.EqualTo(new[] { _existing }));
            Assert.That(_repository.LastVersion, Is.EqualTo(Version));
            Assert.That(history.Action, Is.EqualTo("Delete"));
            Assert.That(history.EntityId, Is.EqualTo(_existing.Id));
            Assert.That(history.NewValues, Is.Null);
            Assert.That(JsonDocument.Parse(history.OldValues!).RootElement.GetProperty("Manufacturer").GetString(),
                Is.EqualTo("Maker A"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor));
        });
    }

    [Test]
    public async Task Delete_WhenInUse_ReturnsInUseWithoutRemoving()
    {
        _repository.InUse.Add(_existing.Id);

        var result = await _delete.Handle(
            new DeleteInputProductCommand(_existing.Id, Convert.ToBase64String(Version)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(InputProductErrors.InUse));
            Assert.That(_repository.Removed, Is.Empty);
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_WhenProductMissing_ReturnsNotFound()
    {
        var result = await _delete.Handle(
            new DeleteInputProductCommand(Guid.NewGuid(), Convert.ToBase64String(Version)), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
        Assert.That(_repository.Removed, Is.Empty);
    }

    [Test]
    public async Task Delete_WhenVersionIsStale_ReturnsConcurrencyConflictBeforeCheckingUse()
    {
        _repository.InUse.Add(_existing.Id);

        var result = await _delete.Handle(
            new DeleteInputProductCommand(_existing.Id, Convert.ToBase64String(StaleVersion)), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(_repository.Removed, Is.Empty);
    }

    [Test]
    public void Commands_WhenCancelled_DoNotWrite()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () => await _create.Handle(
            new CreateInputProductCommand("New", "Fertilizer", "Bag", null, null, null), source.Token));
        Assert.ThrowsAsync<OperationCanceledException>(async () => await _update.Handle(UpdateOf(), source.Token));
        Assert.ThrowsAsync<OperationCanceledException>(async () => await _status.Handle(
            new UpdateInputProductStatusCommand(_existing.Id, false, Version), source.Token));
        Assert.ThrowsAsync<OperationCanceledException>(async () => await _delete.Handle(
            new DeleteInputProductCommand(_existing.Id, Convert.ToBase64String(Version)), source.Token));
        Assert.Multiple(() =>
        {
            Assert.That(_history.Entries, Is.Empty);
            Assert.That(_repository.Items, Has.Count.EqualTo(1));
            Assert.That(_repository.Removed, Is.Empty);
        });
    }

    private sealed class FakeInputProductRepository : IInputProductRepository
    {
        public List<InputProduct> Items { get; } = [];
        public List<InputProduct> Removed { get; } = [];
        public HashSet<Guid> InUse { get; } = [];
        public byte[]? LastVersion { get; private set; }

        public Task<InputProduct?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
        }

        public Task<InputProduct?> GetByNameAndManufacturerAsync(
            string productName, string? manufacturer, Guid? excludedId = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(p =>
                p.ProductName == productName && p.Manufacturer == manufacturer && p.Id != excludedId));
        }

        public Task<InputProduct?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            LastVersion = originalRowVersion;
            return Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
        }

        public Task<bool> IsInUseAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(InUse.Contains(id));
        }

        public Task AddAsync(InputProduct inputProduct, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Items.Add(inputProduct);
            return Task.CompletedTask;
        }

        public void Remove(InputProduct inputProduct) => Removed.Add(inputProduct);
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
