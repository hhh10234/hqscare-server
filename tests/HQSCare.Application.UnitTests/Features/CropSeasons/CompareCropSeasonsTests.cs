using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public class CompareCropSeasonsTests
{
    private CompareCropSeasonsQueryValidator _validator = null!;
    private FakeComparisonQueries _queries = null!;
    private Guid _userId;
    private Guid _zoneId;
    private FakeCurrentUser _currentUser = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CompareCropSeasonsQueryValidator();
        _queries = new FakeComparisonQueries();
        _userId = Guid.NewGuid();
        _zoneId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_userId);
    }

    [Test]
    public void Validator_EmptyZoneId_ShouldHaveValidationError()
    {
        var query = new CompareCropSeasonsQuery(Guid.Empty, [Guid.NewGuid(), Guid.NewGuid()]);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CropSeasonComparisonValidationCodes.ZoneIdRequired);
    }

    [Test]
    public void Validator_EmptyOrNullSeasonIds_ShouldHaveValidationError()
    {
        var query = new CompareCropSeasonsQuery(_zoneId, []);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.SeasonIds)
            .WithErrorCode(CropSeasonComparisonValidationCodes.SeasonIdsRequired);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Validator_EmptySeasonElement_ShouldRejectIndexedIdentifier(int index)
    {
        var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        ids[index] = Guid.Empty;
        var result = _validator.TestValidate(new CompareCropSeasonsQuery(_zoneId, ids));

        result.ShouldHaveValidationErrorFor($"SeasonIds[{index}]")
            .WithErrorCode(CropSeasonComparisonValidationCodes.SeasonIdRequired);
    }

    [Test]
    public void Validator_SingleSeasonId_ShouldRequireAtLeastTwoSeasons()
    {
        var query = new CompareCropSeasonsQuery(_zoneId, [Guid.NewGuid()]);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.SeasonIds)
            .WithErrorCode(CropSeasonComparisonValidationCodes.MinimumSeasonsRequired);
    }

    [Test]
    public void Validator_DuplicateSeasonIds_ShouldNotAllowDuplicates()
    {
        var dupId = Guid.NewGuid();
        var query = new CompareCropSeasonsQuery(_zoneId, [dupId, dupId]);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.SeasonIds)
            .WithErrorCode(CropSeasonComparisonValidationCodes.DuplicateSeasonsNotAllowed);
    }

    [Test]
    public void Validator_MoreThan20Seasons_ShouldExceedMaxLimit()
    {
        var ids = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToList();
        var query = new CompareCropSeasonsQuery(_zoneId, ids);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.SeasonIds)
            .WithErrorCode(CropSeasonComparisonValidationCodes.MaximumSeasonsExceeded);
    }

    [Test]
    public void Validator_ValidParameters_ShouldNotHaveValidationErrors()
    {
        var query = new CompareCropSeasonsQuery(_zoneId, [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()]);
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task Handler_ZoneNotFoundOrForeign_ShouldReturnZoneNotFound()
    {
        _queries.OwnerIdToReturn = null;
        var handler = new CompareCropSeasonsQueryHandler(_queries, _currentUser);

        var result = await handler.Handle(
            new CompareCropSeasonsQuery(_zoneId, [Guid.NewGuid(), Guid.NewGuid()]),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
    }

    [Test]
    public async Task Handler_SeasonBelongingToDifferentZone_ShouldReturnSeasonNotFound()
    {
        _queries.OwnerIdToReturn = _userId;
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        // Only id1 belongs to zone, id2 belongs to another zone/missing
        _queries.MatchingSeasonIdsToReturn = [id1];

        var handler = new CompareCropSeasonsQueryHandler(_queries, _currentUser);
        var result = await handler.Handle(
            new CompareCropSeasonsQuery(_zoneId, [id1, id2]),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task Handler_ValidComparison_ShouldReturnDto()
    {
        _queries.OwnerIdToReturn = _userId;
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        _queries.MatchingSeasonIdsToReturn = [id1, id2];

        var season1Dto = new CropSeasonComparisonItemResponse(
            id1, "Season 1", new DateOnly(2026, 1, 1), null, "Active", "Cat Hoa Loc",
            new CropSeasonYieldComparisonResponse(5000m),
            new CropSeasonFinancialComparisonResponse(10000000m, 3000000m, false, 2000000m, 0, false, 1000000m, 6000000m, 4000000m));
        var season2Dto = new CropSeasonComparisonItemResponse(
            id2, "Season 2", new DateOnly(2026, 6, 1), null, "Active", "Cat Hoa Loc",
            new CropSeasonYieldComparisonResponse(7000m),
            new CropSeasonFinancialComparisonResponse(14000000m, 4000000m, false, 3000000m, 0, false, 1000000m, 8000000m, 6000000m));

        _queries.ComparisonResultToReturn = new CropSeasonComparisonResponse(_zoneId, "Zone 1", Guid.NewGuid(), "Orchard 1", [season1Dto, season2Dto]);

        var handler = new CompareCropSeasonsQueryHandler(_queries, _currentUser);
        var result = await handler.Handle(
            new CompareCropSeasonsQuery(_zoneId, [id1, id2]),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.ZoneId, Is.EqualTo(_zoneId));
        Assert.That(result.Value.Seasons, Has.Count.EqualTo(2));
        Assert.That(result.Value.Seasons[0].YieldMetrics.TotalActualYieldKg, Is.EqualTo(5000m));
    }

    private sealed class FakeComparisonQueries : ICropSeasonQueries
    {
        public Guid? OwnerIdToReturn { get; set; }
        public List<Guid> MatchingSeasonIdsToReturn { get; set; } = [];
        public CropSeasonComparisonResponse? ComparisonResultToReturn { get; set; }

        public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(OwnerIdToReturn);
        }

        public Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(
            Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Guid>>(MatchingSeasonIdsToReturn);
        }

        public Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(
            Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ComparisonResultToReturn);
        }

        public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
            Guid cropSeasonId, Guid ownerId, DateOnly todayVn, int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
            Guid cropSeasonId, Guid ownerId, int limit, AdjustmentHistoryCursor? cursor, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
