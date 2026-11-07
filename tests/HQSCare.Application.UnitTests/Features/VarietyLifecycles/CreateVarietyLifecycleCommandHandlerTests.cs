using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class CreateVarietyLifecycleCommandHandlerTests
{
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeVarietyLifecycleRepository _lifecycleRepo = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeInventoryItemRepository _inventoryRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private Guid _ownerId;
    private Guid _varietyId;
    private MemberOrchard _orchard = null!;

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
            MasterDataStatus.Active,
            [1, 2, 3, 4, 5, 6, 7, 8]);
    }

    private CreateVarietyLifecycleCommandHandler CreateHandler()
    {
        return new CreateVarietyLifecycleCommandHandler(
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

        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_OrchardInactive_ReturnsOrchardInactive()
    {
        _orchard.Deactivate("Suspended");

        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
    }

    [Test]
    public async Task Handle_VarietyNotFound_ReturnsVarietyNotFound()
    {
        _varietyQueries.Varieties.Clear();

        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_ActiveLifecycleAlreadyExists_ReturnsConflict()
    {
        var existing = VarietyLifecycle.Create(
            _orchard.Id,
            _varietyId,
            new DateOnly(2026, 1, 1)).Value;

        _lifecycleRepo.Lifecycles.Add(existing);

        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode));
    }

    [Test]
    public async Task Handle_InventoryItemBelongsToOtherOrchard_ReturnsInventoryItemNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var foreignItem = InventoryItem.CreateConsumableMaterial(
            otherOrchardId,
            "Fertilizer A",
            Guid.NewGuid()).Value;
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.Id))!.SetValue(foreignItem, itemId);

        _inventoryRepo.Items.Add(foreignItem);

        var stage = CreateValidStage(defaultInventoryItemId: itemId);
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_ValidCommand_CreatesLifecycleAndAudit_ReturnsCreatedResponseDto()
    {
        var itemId = Guid.NewGuid();
        var item = InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "Fertilizer A",
            Guid.NewGuid()).Value;
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.Id))!.SetValue(item, itemId);
        _inventoryRepo.Items.Add(item);

        var stage = CreateValidStage(defaultInventoryItemId: itemId);
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.VarietyId, Is.EqualTo(_varietyId));
        Assert.That(result.Value.Version, Is.EqualTo(1));
        Assert.That(result.Value.IsCurrent, Is.True);
        Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 11, 7)));

        Assert.That(_lifecycleRepo.Lifecycles, Has.Count.EqualTo(1));
        var savedLifecycle = _lifecycleRepo.Lifecycles[0];
        Assert.That(savedLifecycle.MemberOrchardId, Is.EqualTo(_orchard.Id));
        Assert.That(savedLifecycle.Stages, Has.Count.EqualTo(1));

        Assert.That(_historyRepo.Entries, Has.Count.EqualTo(1));
        var history = _historyRepo.Entries[0];
        Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
        Assert.That(history.Action, Is.EqualTo("Create"));
        Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
    }

    [Test]
    public async Task Handle_DuplicateStageOrder_ReturnsDuplicateStageOrder()
    {
        var stages = new List<CreateLifecycleStageInput>
        {
            CreateValidStage(),
            CreateValidStage()
        };
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), stages);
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
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [stage]);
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
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [stage]);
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
        var command = new CreateVarietyLifecycleCommand(_varietyId, new DateOnly(2026, 11, 7), [stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired.Code));
    }

    private static CreateLifecycleStageInput CreateValidStage(Guid? defaultInventoryItemId = null) =>
        new()
        {
            StageOrder = 1,
            StageName = "Vegetative",
            TechnicalGuidance = "Monitor growth",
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
                            DefaultQuantity = defaultInventoryItemId.HasValue ? 5.0m : null
                        }
                    ]
                }
            ]
        };
}
