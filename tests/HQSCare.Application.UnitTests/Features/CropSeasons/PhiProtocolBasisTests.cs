using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class PhiProtocolBasisTests
{
    private static readonly DateOnly _seasonStart = new(2026, 11, 1);
    private static readonly DateOnly _proposed = new(2026, 12, 1);
    private static readonly DateOnly _harvest = _proposed.AddDays(7);

    [Test]
    public void ValidatePhiTransition_WhenActionIsRenamedMovedAndDemotedWithLowerCutoff_RejectsShortening()
    {
        var (protocol, _, _, product) = BuildProtocol(pinProduct: true);
        var change = Proposal(product!.Id) with
        {
            CareType = "Late treatment", EnforcementLevel = CareEnforcementLevel.Advisory, PreHarvestCutoffDays = 7
        };

        var result = Validate(protocol, product, change, stageOrder: 2);

        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.PhiShorteningForbidden));
    }

    [TestCase("removed action")]
    [TestCase("removed material")]
    [TestCase("removed quantity")]
    [TestCase("lower quantity")]
    [TestCase("new use instructions")]
    [TestCase("new dose text")]
    [TestCase("new registration")]
    [TestCase("lower enforcement")]
    public void ValidatePhiTransition_WhenPublishedBasisWouldChangeWithoutEvidence_RejectsChange(string changeName)
    {
        var (protocol, _, _, product) = BuildProtocol(pinProduct: true);
        var change = Proposal(product!.Id);
        CreateCareActionInput[] changes = changeName switch
        {
            "removed action" => [],
            "removed material" => [change with { DefaultInputProductId = null, DefaultQuantity = null }],
            "removed quantity" => [change with { DefaultQuantity = null }],
            "lower quantity" => [change with { DefaultQuantity = 1m }],
            "new use instructions" => [change with { Instructions = "Apply to soil" }],
            "new dose text" => [change with { RecommendedDosage = "2 kg" }],
            "lower enforcement" => [change with { EnforcementLevel = CareEnforcementLevel.Recommended }],
            _ => [change]
        };
        if (changeName == "new registration")
        {
            product.Update(product.ProductName, product.Category, product.PurchasePackage, null, null, null,
                registrationCode: "NEW-REG", preHarvestIntervalDays: 7);
        }

        var result = Validate(protocol, product, changes);

        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ValidatePhiTransition_When2017ActionMovesWithItsOriginalBasis_AllowsVersionUpdate(bool pinProduct)
    {
        var (protocol, action, _, product) = BuildProtocol(pinProduct);
        var change = Proposal(product!.Id) with { CareType = "Crop protection", PreHarvestCutoffDays = 11 };

        var result = Validate(protocol, product, change, stageOrder: 2);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(protocol.StandardVersion, Is.EqualTo("2017"));
            Assert.That(action.PreHarvestCutoffDays, Is.EqualTo(10));
        });
    }

    [Test]
    public void ValidatePhiTransition_When2017ProductHasNoSnapshot_BlocksDropBelowDocumentedCutoff()
    {
        var (protocol, _, _, product) = BuildProtocol(pinProduct: false);
        var result = Validate(protocol, product!, Proposal(product!.Id) with { PreHarvestCutoffDays = 7 });

        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.PhiShorteningForbidden));
    }

    [TestCase("missing linked application")]
    [TestCase("dose unit")]
    [TestCase("application use")]
    [TestCase("application method")]
    [TestCase("registration")]
    public async Task ReadAsync_WhenNumberMatchesUnrelatedLabel_CannotProveLaterDateSafe(string difference)
    {
        var (_, action, season, product) = BuildProtocol(pinProduct: true, cutoff: 7);
        var label = Label(season, product!.Id);
        label = difference switch
        {
            "dose unit" => label with { DoseUnit = "KG" },
            "application use" => label with { ApplicationUse = "Disease" },
            "application method" => label with { ApplicationMethod = "Soil drench" },
            "registration" => label with { RegistrationCode = "REPLACED" },
            _ => label
        };
        PhiScheduleApplicationContext[] contexts = difference == "missing linked application" ? [] : [new("Pest", "Foliar", "L")];

        var basis = await new PhiScheduleEvidence(new ScheduleQueries([label], contexts))
            .ReadAsync(season, action, [_proposed], CancellationToken.None);

        var decision = PhiScheduleRules.AssessExecution(action, _proposed.AddDays(-1), _proposed, basis, recurringChange: false);
        Assert.That(decision, Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient));
    }

    [TestCase(CareEnforcementLevel.Mandatory)]
    [TestCase(CareEnforcementLevel.Recommended)]
    [TestCase(CareEnforcementLevel.Advisory)]
    public async Task ReadAsync_WhenVerifiedApplicationAndLabelMatch_AllowsExactBoundary(CareEnforcementLevel level)
    {
        var (_, action, season, product) = BuildProtocol(pinProduct: false, cutoff: 7, level: level);
        var label = Label(season, product!.Id);
        var unrelated = label with { EvidenceId = Guid.NewGuid(), DoseUnit = "KG" };
        var basis = await new PhiScheduleEvidence(new ScheduleQueries([label, unrelated], [new("Pest", "Foliar", "L")]))
            .ReadAsync(season, action, [_proposed], CancellationToken.None);

        var decision = PhiScheduleRules.AssessExecution(action, _proposed.AddDays(-1), _proposed, basis, recurringChange: false);
        Assert.That(decision, Is.EqualTo(Error.None));
    }

    [Test]
    public async Task ReadAsync_WhenMatchingLabelRequiresLongerInterval_RejectsShortening()
    {
        var (_, action, season, product) = BuildProtocol(pinProduct: true, cutoff: 7);
        var label = Label(season, product!.Id) with { PreHarvestIntervalDays = 8 };
        var basis = await new PhiScheduleEvidence(new ScheduleQueries([label], [new("Pest", "Foliar", "L")]))
            .ReadAsync(season, action, [_proposed], CancellationToken.None);

        var decision = PhiScheduleRules.AssessExecution(action, _proposed.AddDays(-1), _proposed, basis, recurringChange: false);
        Assert.That(decision, Is.EqualTo(CropSeasonErrors.PhiShorteningForbidden));
    }

    [TestCase(7)]
    [TestCase(null)]
    public async Task ReadAsync_WhenActionHasNoMaterial_PreservesApplicableScheduleRules(int? cutoff)
    {
        var (_, action, season, _) = BuildProtocol(pinProduct: false, cutoff: cutoff, hasProduct: false);
        var basis = await new PhiScheduleEvidence(new ScheduleQueries([], []))
            .ReadAsync(season, action, [_proposed], CancellationToken.None);

        var decision = PhiScheduleRules.AssessExecution(action, _proposed.AddDays(-1), _proposed, basis, recurringChange: false);
        Assert.That(decision, Is.EqualTo(Error.None));
    }

    private static (VarietyLifecycle Protocol, CareAction Action, CropSeason Season, InputProduct? Product) BuildProtocol(
        bool pinProduct, int? cutoff = 10, CareEnforcementLevel level = CareEnforcementLevel.Mandatory, bool hasProduct = true)
    {
        var orchardId = Guid.NewGuid();
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var boundary = geometry.CreatePolygon(
        [
            new(106.0, 10.0), new(106.1, 10.0), new(106.1, 10.1), new(106.0, 10.1), new(106.0, 10.0)
        ]);
        var zone = Zone.Create(orchardId, "North zone", boundary);
        var protocol = VarietyLifecycle.Create(orchardId, Guid.NewGuid(), _seasonStart).Value;
        var lifecycleStage = protocol.AddLifecycleStage(1, "Production").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Preharvest").Value;
        var product = hasProduct
            ? InputProduct.Create("Registered treatment", "Crop protection", "Container", registrationCode: "REG-1", preHarvestIntervalDays: 7)
            : null;
        var action = seasonalStage.AddCareAction("Spray", CareActionRecurrence.OneTime, null, "Inspection",
            instructions: "Use documented method", defaultInputProductId: product?.Id, defaultQuantity: hasProduct ? 2m : null,
            defaultInputProduct: product, enforcementLevel: level, recommendedDosage: hasProduct ? "2 L" : null,
            preHarvestCutoffDays: cutoff).Value;
        if (pinProduct)
        {
            action.PinProductBasis(product!);
        }

        var season = CropSeason.Create(zone.Id, protocol.VarietyId, lifecycleStage.Id, protocol.Id,
            seasonalStage.Id, "Season", _seasonStart, baselineLifecycle: protocol, zone: zone).Value;
        return (protocol, action, season, product);
    }

    private static CreateCareActionInput Proposal(Guid productId) => new()
    {
        CareType = "Spray", Recurrence = "OneTime", Milestone = "Inspection", Instructions = "Use documented method",
        DefaultInputProductId = productId, DefaultQuantity = 2m, RecommendedDosage = "2 L",
        EnforcementLevel = CareEnforcementLevel.Mandatory, PreHarvestCutoffDays = 10
    };

    private static Result Validate(VarietyLifecycle protocol, InputProduct product, CreateCareActionInput change, int stageOrder = 1) =>
        Validate(protocol, product, [change], stageOrder);

    private static Result Validate(VarietyLifecycle protocol, InputProduct product, IEnumerable<CreateCareActionInput> changes, int stageOrder = 1) =>
        ProtocolPublicationHelper.ValidatePhiTransition(protocol,
        [
            new()
            {
                StageOrder = stageOrder, StageName = "Production",
                SeasonalStages = [new() { StageOrder = 1, StageName = "Preharvest", CareActions = changes.ToList() }]
            }
        ], new Dictionary<Guid, InputProduct> { [product.Id] = product });

    private static PhiVerifiedLabelBasisResponse Label(CropSeason season, Guid productId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, productId, season.VarietyId, "REG-1", "1", "Signed label",
            "Pest", "Foliar", 1m, 3m, "L", _seasonStart, null, 7, null);

    private sealed class ScheduleQueries(
        IReadOnlyList<PhiVerifiedLabelBasisResponse> labels,
        IReadOnlyList<PhiScheduleApplicationContext> contexts) : IPhiComplianceQueries
    {
        public Task<DateOnly?> GetVerifiedEarliestHarvestDateAsync(Guid cropSeasonId, Guid zoneId, CancellationToken ct) =>
            Task.FromResult<DateOnly?>(_harvest);

        public Task<IReadOnlyList<PhiVerifiedLabelBasisResponse>> GetVerifiedLabelBasisAsync(
            Guid cropSeasonId, Guid zoneId, Guid inputProductId, DateOnly useDate, CancellationToken ct) => Task.FromResult(labels);

        public Task<IReadOnlyList<PhiScheduleApplicationContext>> GetVerifiedScheduleApplicationContextsAsync(
            Guid cropSeasonId, Guid zoneId, Guid varietyId, Guid careActionId, Guid inputProductId, decimal plannedQuantity,
            CancellationToken ct) => Task.FromResult(contexts);

        public Task<PhiAssessmentResponse> AssessAsync(
            Guid cropSeasonId, Guid zoneId, Guid? harvestRecordId, Guid? deliveryLotId, DateOnly? harvestDate, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<PhiAssessmentTarget, PhiAssessmentResponse>> AssessBatchAsync(
            IReadOnlyCollection<PhiAssessmentTarget> targets, CancellationToken ct) => throw new NotSupportedException();
    }
}
