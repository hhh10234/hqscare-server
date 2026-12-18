using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public class GetCropSeasonResultsQueryHandlerTests
{
    private Guid _ownerId;
    private Guid _cropSeasonId;
    private FakeCurrentUser _currentUser = null!;
    private FakeSeasonQueries _seasonQueries = null!;
    private FakeResultQueries _resultQueries = null!;
    private FakeTimeProvider _timeProvider = null!;
    private GetCropSeasonResultsQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _cropSeasonId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _seasonQueries = new FakeSeasonQueries { OwnerId = _ownerId };
        _resultQueries = new FakeResultQueries();
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 27, 17, 30, 0, TimeSpan.Zero));
        _handler = new GetCropSeasonResultsQueryHandler(_seasonQueries, _resultQueries, _currentUser, _timeProvider);
    }

    private CropSeasonProductionResultsResponse CreateResults() =>
        new(
            _cropSeasonId,
            "Season 2026",
            Guid.NewGuid(),
            "Zone A",
            Guid.NewGuid(),
            "Cat Chu",
            CropSeasonStatus.Active,
            new DateOnly(2026, 1, 1),
            null,
            new DateOnly(2026, 11, 28),
            IsProvisional: true,
            HasHarvest: false,
            new CropSeasonYieldResultsResponse(0, 0m, 0m, 0m, 0m, []),
            new CropSeasonFinancialResultsResponse(0m, 0, 0m, false, 0m, 0, false, 0m, false, 0m, 0m),
            new ToolPurchaseSpendingResponse(new DateOnly(2026, 1, 1), new DateOnly(2026, 11, 28), 0, 0m, false));

    [Test]
    public async Task Handle_SeasonNotFound_ShouldReturnCropSeasonNotFound_AndNotReadResults()
    {
        _seasonQueries.OwnerId = null;
        var query = new GetCropSeasonResultsQuery(_cropSeasonId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_resultQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_SeasonOwnedByAnotherUser_ShouldReturnCropSeasonNotFound_AndNotReadResults()
    {
        _seasonQueries.OwnerId = Guid.NewGuid();
        var query = new GetCropSeasonResultsQuery(_cropSeasonId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_resultQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_ResultsMissing_ShouldReturnCropSeasonNotFound()
    {
        _seasonQueries.OwnerId = _ownerId;
        _resultQueries.Results = null;
        var query = new GetCropSeasonResultsQuery(_cropSeasonId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_resultQueries.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_OwnedSeason_ShouldReturnResults_WithVietnamTodayAsOfDate()
    {
        _seasonQueries.OwnerId = _ownerId;
        var expected = CreateResults();
        _resultQueries.Results = expected;
        var query = new GetCropSeasonResultsQuery(_cropSeasonId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expected));
            Assert.That(_resultQueries.LastAsOfDate, Is.EqualTo(new DateOnly(2026, 11, 28)));
            Assert.That(_resultQueries.LastCropSeasonId, Is.EqualTo(_cropSeasonId));
        });
    }

    private sealed class FakeSeasonQueries : ISeasonProductionSummaryQueries
    {
        public Guid? OwnerId { get; set; }

        public Task<Guid?> GetOrchardOwnerIdByCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default) =>
            Task.FromResult(OwnerId);

        public Task<bool> IsPublishedAsync(Guid cropSeasonId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<SeasonProductionSummaryPreviewResponse?> GetPreviewAsync(Guid cropSeasonId, CancellationToken ct = default) =>
            Task.FromResult<SeasonProductionSummaryPreviewResponse?>(null);

        public Task<SeasonProductionSummaryResponse?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken ct = default) =>
            Task.FromResult<SeasonProductionSummaryResponse?>(null);
    }

    private sealed class FakeResultQueries : ICropSeasonQueries
    {
        public CropSeasonProductionResultsResponse? Results { get; set; }
        public int CallCount { get; private set; }
        public DateOnly? LastAsOfDate { get; private set; }
        public Guid? LastCropSeasonId { get; private set; }

        public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default)
        {
            CallCount++;
            LastCropSeasonId = cropSeasonId;
            LastAsOfDate = asOfDate;
            return Task.FromResult(Results);
        }

        public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
            Guid cropSeasonId, Guid ownerId, DateOnly todayVn, int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
            Guid cropSeasonId, Guid ownerId, int limit, AdjustmentHistoryCursor? cursor, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
