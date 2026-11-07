using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class UpdateVarietyLifecycleCommandHandlerTests
{
    private const string _validRowVersion = "AQIDBAUGBwg=";
    private static readonly byte[] _rowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string[] _allowedActions = ["Create", "Update", "Delete", "StatusChange"];

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeVarietyLifecycleRepository _lifecycleRepo = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeInventoryItemRepository _inventoryRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private Guid _ownerId;
    private Guid _varietyId;
    private MemberOrchard _orchard = null!;
    private VarietyLifecycle _currentLifecycle = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();

        _orchardRepo = new FakeMemberOrchardRepository();
        _lifecycleRepo = new FakeVarietyLifecycleRepository();
        _varietyQueries = new FakeVarietyQueries();
        _inventoryRepo = new FakeInventoryItemRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("ORC-001", "Green Orchard", "123 Farm Rd", ownerId: _ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _varietyQueries.Varieties[_varietyId] = new VarietyDto(
            _varietyId,
            Guid.NewGuid(),
            "Fruit",
            "VAR-01",
            "Mango Variety",
            "Description",
            HQSCare.Domain.Enums.MasterDataStatus.Active,
            [1, 2, 3, 4, 5, 6, 7, 8]);

        _currentLifecycle = VarietyLifecycle.Create(
            _orchard.Id,
            _varietyId,
            new DateOnly(2026, 1, 1)).Value;

        typeof(VarietyLifecycle).GetProperty(nameof(VarietyLifecycle.RowVersion))!
            .SetValue(_currentLifecycle, _rowVersionBytes);

        _lifecycleRepo.Lifecycles.Add(_currentLifecycle);
    }

    private UpdateVarietyLifecycleCommandHandler CreateHandler()
    {
        return new UpdateVarietyLifecycleCommandHandler(
            _orchardRepo,
            _lifecycleRepo,
            _varietyQueries,
            _inventoryRepo,
            _historyRepo,
            new FakeCurrentUser(_ownerId),
            new FakeClientIpProvider("127.0.0.1"),
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public async Task Handle_OwnerHasNoOrchard_ReturnsNotFound()
    {
        _orchardRepo.Orchards.Clear();

        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_OrchardInactive_ReturnsOrchardInactive()
    {
        _orchard.Deactivate("Suspended");

        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
    }

    [Test]
    public async Task Handle_LifecycleNotFound_ReturnsNotFound()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_LifecycleBelongsToOtherOrchard_ReturnsNotFoundMasking()
    {
        var otherOrchardId = Guid.NewGuid();
        var foreignLifecycle = VarietyLifecycle.Create(
            otherOrchardId,
            _varietyId,
            new DateOnly(2026, 1, 1)).Value;

        _lifecycleRepo.Lifecycles.Add(foreignLifecycle);

        var command = new UpdateVarietyLifecycleCommand(
            foreignLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_TargetIsHistoricalVersion_ReturnsCannotUpdateHistoricalVersion()
    {
        // Deactivate target lifecycle so it becomes historical
        typeof(VarietyLifecycle).GetProperty(nameof(VarietyLifecycle.IsCurrent))!
            .SetValue(_currentLifecycle, false);

        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode));
    }

    [Test]
    public async Task Handle_RowVersionMismatch_ReturnsConcurrencyConflict()
    {
        var staleRowVersion = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);

        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            staleRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task Handle_EffectiveDatePrecedesCurrent_ReturnsEffectiveDatePrecedesCurrent()
    {
        // current is 2026-01-01, new is 2025-12-31 (earlier)
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2025, 12, 31),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode));
    }

    [Test]
    public async Task Handle_ValidUpdate_DeactivatesPreviousAndCreatesNewVersionAndChangeHistory()
    {
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "  Annual variety update  ",
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Version, Is.EqualTo(2));
        Assert.That(result.Value.IsCurrent, Is.True);
        Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 11, 7)));

        Assert.That(_currentLifecycle.IsCurrent, Is.False);
        Assert.That(_lifecycleRepo.OriginalRowVersions, Contains.Key(_currentLifecycle.Id));

        Assert.That(_historyRepo.Entries, Has.Count.EqualTo(1));
        var history = _historyRepo.Entries[0];
        Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
        Assert.That(history.Action, Is.EqualTo("Update"));
        Assert.That(_allowedActions, Does.Contain(history.Action),
            "ChangeHistory action must satisfy CK_ChangeHistories_Action check constraint");
        Assert.That(history.Reason, Is.EqualTo("Annual variety update")); // trimmed!
        Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
    }

    [Test]
    public async Task Handle_InventoryItemBelongsToOtherOrchard_ReturnsNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var foreignItem = InventoryItem.CreateConsumableMaterial(
            otherOrchardId,
            "Foreign Fertilizer",
            Guid.NewGuid()).Value;
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.Id))!.SetValue(foreignItem, itemId);

        _inventoryRepo.Items.Add(foreignItem);

        var stage = CreateValidStage(defaultInventoryItemId: itemId);
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_InventoryItemDoesNotExist_ReturnsNotFound()
    {
        var nonExistentItemId = Guid.NewGuid();
        var stage = CreateValidStage(defaultInventoryItemId: nonExistentItemId);
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_ValidUpdate_WithInventoryItemHavingStockUnit_PopulatesUnitMetadataInResponse()
    {
        var unit = Unit.Create("KG", "Kilogram");
        var itemId = Guid.NewGuid();
        var item = InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "Organic NPK 10-10-10",
            unit.Id).Value;
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.Id))!.SetValue(item, itemId);
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.StockUnit))!.SetValue(item, unit);
        _inventoryRepo.Items.Add(item);

        var stage = CreateValidStage(defaultInventoryItemId: itemId, quantity: 2.5m);
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Update with inventory unit",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var careAction = result.Value.Stages[0].SeasonalStages[0].CareActions[0];
        Assert.That(careAction.DefaultInventoryItemId, Is.EqualTo(itemId));
        Assert.That(careAction.DefaultItemName, Is.EqualTo("Organic NPK 10-10-10"));
        Assert.That(careAction.UnitCode, Is.EqualTo("KG"));
        Assert.That(careAction.UnitName, Is.EqualTo("Kilogram"));
        Assert.That(careAction.DefaultQuantity, Is.EqualTo(2.5m));
    }

    [Test]
    public async Task Handle_ValidUpdate_WithNullReason_SucceedsAndAuditsWithNullReason()
    {
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            null,
            [CreateValidStage()]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_historyRepo.Entries, Has.Count.EqualTo(1));
        var history = _historyRepo.Entries[0];
        Assert.That(history.Reason, Is.Null);
    }

    [Test]
    public async Task Handle_DuplicateStageOrder_ReturnsDuplicateStageOrder()
    {
        var stages = new List<CreateLifecycleStageInput>
        {
            CreateValidStage(),
            CreateValidStage()
        };
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            stages);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.DuplicateStageOrder.Code));
    }

    [Test]
    public async Task Handle_DuplicateSeasonalStageOrder_ReturnsDuplicateStageOrder()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Vegetative",
            SeasonalStages =
            [
                new CreateSeasonalStageInput { StageOrder = 1, StageName = "SS1", CareActions = [] },
                new CreateSeasonalStageInput { StageOrder = 1, StageName = "SS2", CareActions = [] }
            ]
        };
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.DuplicateStageOrder.Code));
    }

    [Test]
    public async Task Handle_CareActionInvalidQuantity_ReturnsInvalidDefaultQuantity()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Vegetative",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS1",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            DefaultQuantity = -2.0m
                        }
                    ]
                }
            ]
        };
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.InvalidDefaultQuantity.Code));
    }

    [Test]
    public async Task Handle_NoSeasonalStagesInLifecycle_ReturnsSeasonalStagesRequired()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Vegetative",
            SeasonalStages = []
        };
        var command = new UpdateVarietyLifecycleCommand(
            _currentLifecycle.Id,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired.Code));
    }

    private static CreateLifecycleStageInput CreateValidStage(Guid? defaultInventoryItemId = null, decimal? quantity = null) =>
        new()
        {
            StageOrder = 1,
            StageName = "Vegetative",
            TechnicalGuidance = "Guidance note",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "Early vegetative",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            Milestone = null,
                            Instructions = "Water daily",
                            DefaultInventoryItemId = defaultInventoryItemId,
                            DefaultQuantity = defaultInventoryItemId.HasValue ? (quantity ?? 5.0m) : null
                        }
                    ]
                }
            ]
        };
}
