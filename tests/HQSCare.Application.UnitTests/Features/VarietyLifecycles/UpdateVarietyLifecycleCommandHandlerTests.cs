using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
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
public sealed class UpdateVarietyLifecycleCommandHandlerTests
{
    private const string _validRowVersion = "AQIDBAUGBwg=";
    private static readonly byte[] _rowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string[] _allowedActions = ["Create", "Update", "Delete", "StatusChange"];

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
    private VarietyLifecycle _currentLifecycle = null!;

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

        _currentLifecycle = VarietyLifecycle.CreatePublished(
            _varietyId,
            "VG-MANGO-001",
            "Cooperative Mango VietGAP Protocol",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1),
            _repId,
            "Cooperative Rep",
            "Chief Agronomist",
            "VG-CERT-001",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).Value;

        typeof(VarietyLifecycle).GetProperty(nameof(VarietyLifecycle.RowVersion))!
            .SetValue(_currentLifecycle, _rowVersionBytes);

        _lifecycleRepo.Lifecycles.Add(_currentLifecycle);
    }

    private UpdateVarietyLifecycleCommandHandler CreateHandler()
    {
        return new UpdateVarietyLifecycleCommandHandler(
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

    private UpdateVarietyLifecycleCommand BuildCommand(
        Guid? id = null,
        DateOnly? effectiveDate = null,
        string? rowVersion = null,
        string? reason = "Annual revision",
        List<CreateLifecycleStageInput>? stages = null,
        string? changeSummary = "Updated irrigation timing") =>
        new(
            id ?? _currentLifecycle.Id,
            effectiveDate ?? new DateOnly(2026, 11, 7),
            rowVersion ?? _validRowVersion,
            reason,
            stages ?? [CreateValidStage()],
            ProtocolName: "Cooperative Mango VietGAP Protocol v2",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-002",
            ChangeSummary: changeSummary);

    [Test]
    public async Task Handle_LifecycleNotFound_ReturnsNotFound()
    {
        var command = BuildCommand(id: Guid.NewGuid());
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_TargetIsHistoricalVersion_ReturnsCannotUpdateHistoricalVersion()
    {
        typeof(VarietyLifecycle).GetProperty(nameof(VarietyLifecycle.IsCurrent))!
            .SetValue(_currentLifecycle, false);

        var command = BuildCommand();
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode));
    }

    [Test]
    public async Task Handle_RowVersionMismatch_ReturnsConcurrencyConflict()
    {
        var staleRowVersion = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);
        var command = BuildCommand(rowVersion: staleRowVersion);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task Handle_EffectiveDatePrecedesCurrent_ReturnsEffectiveDatePrecedesCurrent()
    {
        var command = BuildCommand(effectiveDate: new DateOnly(2025, 12, 31));
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode));
    }

    [Test]
    public async Task Handle_MissingChangeSummaryWhenPublishingPublishedVersion_ReturnsChangeSummaryRequired()
    {
        var command = BuildCommand(reason: null, changeSummary: null);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ChangeSummaryRequiredCode));
    }

    [Test]
    public async Task Handle_ValidUpdate_SupersedesPreviousAndCreatesNewVersionAndChangeHistory()
    {
        var command = BuildCommand(reason: "  Annual variety update  ", changeSummary: null);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Version, Is.EqualTo(2));
        Assert.That(result.Value.IsCurrent, Is.True);
        Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 11, 7)));

        Assert.That(_currentLifecycle.IsCurrent, Is.False);
        Assert.That(_currentLifecycle.Status, Is.EqualTo(ProtocolLifecycleStatus.Superseded));
        Assert.That(_lifecycleRepo.OriginalRowVersions, Contains.Key(_currentLifecycle.Id));

        Assert.That(_historyRepo.Entries, Has.Count.EqualTo(1));
        var history = _historyRepo.Entries[0];
        Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
        Assert.That(history.Action, Is.EqualTo("Update"));
        Assert.That(_allowedActions, Does.Contain(history.Action),
            "ChangeHistory action must satisfy CK_ChangeHistories_Action check constraint");
        Assert.That(history.Reason, Is.EqualTo("Annual variety update"));
        Assert.That(history.ChangedBy, Is.EqualTo(_repId));
    }

    [Test]
    public async Task Handle_ProhibitedInputProduct_ReturnsProhibitedError()
    {
        var banned = InputProduct.Create(
            "Banned Insecticide",
            "Pesticide",
            "Bottle 500ml",
            vietGapPermittedStatus: VietGapPermittedStatus.Prohibited);
        _inputProductRepo.Products.Add(banned);

        var stage = CreateValidStage(defaultInputProductId: banned.Id);
        var command = BuildCommand(stages: [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ProhibitedInputProductCode));
    }

    [Test]
    public async Task Handle_InputProductDoesNotExist_ReturnsNotFound()
    {
        var stage = CreateValidStage(defaultInputProductId: Guid.NewGuid());
        var command = BuildCommand(stages: [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_ValidUpdate_WithInputProductMetadata_PopulatesVietGapFieldsInResponse()
    {
        var product = InputProduct.Create(
            "Organic NPK 10-10-10",
            "Fertilizer",
            "Bag 25kg",
            registrationCode: "MARD-NPK-10",
            vietGapPermittedStatus: VietGapPermittedStatus.Restricted,
            preHarvestIntervalDays: 7,
            reEntryIntervalHours: 12);
        _inputProductRepo.Products.Add(product);

        var stage = CreateValidStage(defaultInputProductId: product.Id, quantity: 2.5m);
        var command = BuildCommand(stages: [stage]);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var careAction = result.Value.Stages[0].SeasonalStages[0].CareActions[0];
        Assert.That(careAction.DefaultInputProductId, Is.EqualTo(product.Id));
        Assert.That(careAction.DefaultInputProductName, Is.EqualTo("Organic NPK 10-10-10"));
        Assert.That(careAction.DefaultInputProductRegistrationCode, Is.EqualTo("MARD-NPK-10"));
        Assert.That(careAction.PreHarvestIntervalDays, Is.EqualTo(7));
        Assert.That(careAction.DefaultQuantity, Is.EqualTo(2.5m));
    }

    [Test]
    public async Task Handle_DuplicateStageOrder_ReturnsDuplicateStageOrder()
    {
        var stages = new List<CreateLifecycleStageInput>
        {
            CreateValidStage(),
            CreateValidStage()
        };
        var command = BuildCommand(stages: stages);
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
        var command = BuildCommand(stages: [stage]);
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
        var command = BuildCommand(stages: [stage]);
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
        var command = BuildCommand(stages: [stage]);
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired.Code));
    }

    private static CreateLifecycleStageInput CreateValidStage(Guid? defaultInputProductId = null, decimal? quantity = null) =>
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
                            DefaultInputProductId = defaultInputProductId,
                            DefaultQuantity = defaultInputProductId.HasValue ? (quantity ?? 5.0m) : null,
                            EnforcementLevel = CareEnforcementLevel.Mandatory
                        }
                    ]
                }
            ]
        };
}
