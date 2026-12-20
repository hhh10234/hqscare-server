using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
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
    private FakeProtocolAdoptionRepository _adoptionRepo = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeInputProductRepository _inputProductRepo = null!;
    private FakeLifecycleUserRepository _userRepo = null!;
    private FakeLifecycleNotificationRepository _notificationRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private Guid _repId;
    private Guid _ownerId;
    private Guid _varietyId;
    private MemberOrchard _orchard = null!;

    [SetUp]
    public void SetUp()
    {
        _repId = Guid.NewGuid();
        _ownerId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();

        _orchardRepo = new FakeMemberOrchardRepository();
        _lifecycleRepo = new FakeVarietyLifecycleRepository();
        _adoptionRepo = new FakeProtocolAdoptionRepository();
        _varietyQueries = new FakeVarietyQueries();
        _inputProductRepo = new FakeInputProductRepository();
        _userRepo = new FakeLifecycleUserRepository();
        _notificationRepo = new FakeLifecycleNotificationRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("Green Orchard", "123 Farm Rd", ownerId: _ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _varietyQueries.Varieties[_varietyId] = new VarietyResponse(
            _varietyId,
            Guid.NewGuid(),
            "Fruit",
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
            _adoptionRepo,
            _varietyQueries,
            _inputProductRepo,
            _userRepo,
            _notificationRepo,
            _historyRepo,
            new FakeCurrentUser(_repId, roles: [Roles.CooperativeRepresentative]),
            new FakeClientIpProvider("127.0.0.1"),
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero)));
    }

    private CreateVarietyLifecycleCommand BuildValidCommand(
        List<CreateLifecycleStageInput>? stages = null,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards,
        List<Guid>? designatedOrchardIds = null,
        bool publishImmediately = true) =>
        new(
            _varietyId,
            new DateOnly(2026, 11, 7),
            stages ?? [CreateValidStage()],
            ProtocolCode: "VG-MANGO-001",
            ProtocolName: "Cooperative Mango VietGAP Protocol",
            StandardCode: "TCVN 11892-1:2017",
            StandardVersion: "2017",
            TechnicalReference: "MARD Circular 48",
            ScopeType: scopeType,
            DesignatedOrchardIds: designatedOrchardIds,
            PublishImmediately: publishImmediately,
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-2026-01");

    [Test]
    public async Task Handle_VarietyNotFound_ReturnsVarietyNotFound()
    {
        _varietyQueries.Varieties.Clear();

        var command = BuildValidCommand();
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

        var command = BuildValidCommand();
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode));
    }

    [Test]
    public async Task Handle_DesignatedOrchardMissing_ReturnsOrchardNotFound()
    {
        var missingOrchardId = Guid.NewGuid();
        var command = BuildValidCommand(
            scopeType: ProtocolScopeType.DesignatedOrchards,
            designatedOrchardIds: [missingOrchardId]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_DesignatedOrchardInactive_ReturnsOrchardInactive()
    {
        _orchard.Deactivate("Suspended");
        var command = BuildValidCommand(
            scopeType: ProtocolScopeType.DesignatedOrchards,
            designatedOrchardIds: [_orchard.Id]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
    }

    [Test]
    public async Task Handle_ProhibitedInputProduct_ReturnsProhibitedInputProductError()
    {
        var banned = InputProduct.Create(
            "Banned Chemical X",
            "Pesticide",
            "Bottle 1L",
            vietGapPermittedStatus: VietGapPermittedStatus.Prohibited);
        _inputProductRepo.Products.Add(banned);

        var stage = CreateValidStage(defaultInputProductId: banned.Id);
        var command = BuildValidCommand([stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ProhibitedInputProductCode));
    }

    [Test]
    public async Task Handle_MissingInputProduct_ReturnsInputProductNotFound()
    {
        var stage = CreateValidStage(defaultInputProductId: Guid.NewGuid());
        var command = BuildValidCommand([stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_ValidCommand_CreatesPublishedProtocolAdoptionsNotificationsAndAudit()
    {
        var product = InputProduct.Create(
            "Organic Fertilizer A",
            "Fertilizer",
            "Bag 25kg",
            vietGapPermittedStatus: VietGapPermittedStatus.Permitted,
            preHarvestIntervalDays: 0);
        _inputProductRepo.Products.Add(product);

        var stage = CreateValidStage(defaultInputProductId: product.Id);
        var command = BuildValidCommand(
            [stage],
            scopeType: ProtocolScopeType.DesignatedOrchards,
            designatedOrchardIds: [_orchard.Id]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.VarietyId, Is.EqualTo(_varietyId));
        Assert.That(result.Value.Version, Is.EqualTo(1));
        Assert.That(result.Value.IsCurrent, Is.True);
        Assert.That(result.Value.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
        Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 11, 7)));

        Assert.That(_lifecycleRepo.Lifecycles, Has.Count.EqualTo(1));
        var savedLifecycle = _lifecycleRepo.Lifecycles[0];
        Assert.That(savedLifecycle.Stages, Has.Count.EqualTo(1));
        Assert.That(savedLifecycle.ApproverCredentialRef, Is.EqualTo("VG-CERT-2026-01"));

        Assert.That(_adoptionRepo.Adoptions, Has.Count.EqualTo(1));
        Assert.That(_adoptionRepo.Adoptions[0].MemberOrchardId, Is.EqualTo(_orchard.Id));
        Assert.That(_adoptionRepo.Adoptions[0].AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));

        Assert.That(_notificationRepo.Notifications, Has.Count.EqualTo(1));
        Assert.That(_notificationRepo.Notifications[0].UserId, Is.EqualTo(_ownerId));

        Assert.That(_historyRepo.Entries, Has.Count.EqualTo(1));
        var history = _historyRepo.Entries[0];
        Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
        Assert.That(history.Action, Is.EqualTo("Create"));
        Assert.That(history.ChangedBy, Is.EqualTo(_repId));
    }

    [Test]
    public async Task Handle_DuplicateStageOrder_ReturnsDuplicateStageOrder()
    {
        var stages = new List<CreateLifecycleStageInput>
        {
            CreateValidStage(),
            CreateValidStage()
        };
        var command = BuildValidCommand(stages);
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
        var command = BuildValidCommand([stage]);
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
        var command = BuildValidCommand([stage]);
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
        var command = BuildValidCommand([stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired.Code));
    }

    private static CreateLifecycleStageInput CreateValidStage(Guid? defaultInputProductId = null) =>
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
                            DefaultInputProductId = defaultInputProductId,
                            DefaultQuantity = defaultInputProductId.HasValue ? 5.0m : null,
                            EnforcementLevel = CareEnforcementLevel.Mandatory
                        }
                    ]
                }
            ]
        };
}
