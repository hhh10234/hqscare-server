using System.Text;
using FluentValidation;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons.Queries;

[TestFixture]
public sealed class GetAdjustmentsHistoryQueryValidatorTests
{
    private static readonly DateTimeOffset _nowUtcCrossVnDay = new(2026, 11, 18, 17, 30, 0, TimeSpan.Zero); // 00:30 VN on 2026-11-19
    private static readonly DateOnly _expectedVnDate = new(2026, 11, 19);

    private GetAdjustmentsHistoryQueryValidator _validator = null!;
    private FakeSeasonalCarePlanQueries _queries = null!;
    private CountingTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private Guid _seasonId;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetAdjustmentsHistoryQueryValidator();
        _queries = new FakeSeasonalCarePlanQueries();
        _timeProvider = new CountingTimeProvider(_nowUtcCrossVnDay);
        _ownerId = Guid.NewGuid();
        _seasonId = Guid.NewGuid();
    }

    [Test]
    public void Validate_EmptyCropSeasonId_ReturnsIdRequired()
    {
        var query = new GetAdjustmentsHistoryQuery(Guid.Empty);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(51)]
    [TestCase(100)]
    public void Validate_LimitOutOfRange_ReturnsLimitOutOfRange(int limit)
    {
        var query = new GetAdjustmentsHistoryQuery(_seasonId, limit);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Limit)
            .WithErrorCode(AdjustCarePlanValidationCodes.LimitOutOfRange);
    }

    [TestCase(1)]
    [TestCase(ICropSeasonQueries.DefaultHistoryLimit)]
    [TestCase(ICropSeasonQueries.MaxHistoryLimit)]
    public void Validate_ValidLimitWithinBounds_PassesValidation(int limit)
    {
        var query = new GetAdjustmentsHistoryQuery(_seasonId, limit);
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_NullCursor_PassesValidation()
    {
        var query = new GetAdjustmentsHistoryQuery(_seasonId, Cursor: null);
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not-valid-base64!")]
    [TestCase("YWJj")]
    public void Validate_InvalidOrBlankNonNullCursor_ReturnsCursorInvalidFormat(string cursor)
    {
        var query = new GetAdjustmentsHistoryQuery(_seasonId, Cursor: cursor);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Cursor)
            .WithErrorCode(AdjustCarePlanValidationCodes.CursorInvalidFormat);
    }

    [Test]
    public void Validate_CursorWithInvalidDateOrEmptyGuidPayload_ReturnsCursorInvalidFormat()
    {
        var invalidDateToken = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("2026-13-01|7c9e6679-7425-40de-944b-e07fc1f90ae7"));
        var emptyGuidToken = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"2026-11-20|{Guid.Empty:D}"));
        var paddedToken = " " + AdjustmentHistoryCursor.Encode(new DateOnly(2026, 11, 20), Guid.NewGuid()) + " ";

        Assert.Multiple(() =>
        {
            _validator.TestValidate(new GetAdjustmentsHistoryQuery(_seasonId, Cursor: invalidDateToken))
                .ShouldHaveValidationErrorFor(x => x.Cursor)
                .WithErrorCode(AdjustCarePlanValidationCodes.CursorInvalidFormat);

            _validator.TestValidate(new GetAdjustmentsHistoryQuery(_seasonId, Cursor: emptyGuidToken))
                .ShouldHaveValidationErrorFor(x => x.Cursor)
                .WithErrorCode(AdjustCarePlanValidationCodes.CursorInvalidFormat);

            _validator.TestValidate(new GetAdjustmentsHistoryQuery(_seasonId, Cursor: paddedToken))
                .ShouldHaveValidationErrorFor(x => x.Cursor)
                .WithErrorCode(AdjustCarePlanValidationCodes.CursorInvalidFormat);
        });
    }

    [Test]
    public void Validate_ValidEncodedCursor_PassesValidation()
    {
        var token = AdjustmentHistoryCursor.Encode(new DateOnly(2026, 11, 20), Guid.NewGuid());
        var query = new GetAdjustmentsHistoryQuery(_seasonId, 20, token);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void CursorHelper_EncodeAndTryDecode_IsDeterministicAndRejectsMalformedInputs()
    {
        var date = new DateOnly(2026, 11, 20);
        var id = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

        var token1 = AdjustmentHistoryCursor.Encode(date, id);
        var token2 = AdjustmentHistoryCursor.Encode(date, id);
        var decodedOk = AdjustmentHistoryCursor.TryDecode(token1, out var decoded);

        var uppercaseGuidBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes($"2026-11-20|{id:D}".ToUpperInvariant()));
        var defaultDateBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes($"0001-01-01|{id:D}"));
        var extraPartBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes($"2026-11-20|{id:D}|extra"));

        Assert.Multiple(() =>
        {
            Assert.That(token1, Is.EqualTo(token2));
            Assert.That(decodedOk, Is.True);
            Assert.That(decoded, Is.EqualTo(new AdjustmentHistoryCursor(date, id)));

            Assert.That(AdjustmentHistoryCursor.TryDecode(null, out _), Is.False);
            Assert.That(AdjustmentHistoryCursor.TryDecode(string.Empty, out _), Is.False);
            Assert.That(AdjustmentHistoryCursor.TryDecode("   ", out _), Is.False);
            Assert.That(AdjustmentHistoryCursor.TryDecode(uppercaseGuidBase64, out _), Is.False);
            Assert.That(AdjustmentHistoryCursor.TryDecode(defaultDateBase64, out _), Is.False);
            Assert.That(AdjustmentHistoryCursor.TryDecode(extraPartBase64, out _), Is.False);

            Assert.That(() => AdjustmentHistoryCursor.Encode(default, id), Throws.TypeOf<ArgumentException>());
            Assert.That(() => AdjustmentHistoryCursor.Encode(date, Guid.Empty), Throws.TypeOf<ArgumentException>());
        });
    }

    [Test]
    public void QueryContracts_AndDiRegistration_ComplyWithArchitectureAndDefaults()
    {
        var services = new ServiceCollection();
        HQSCare.Application.DependencyInjection.AddApplication(services);

        var validatorDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IValidator<GetAdjustmentsHistoryQuery>));
        var overviewValidatorDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IValidator<GetSeasonalCarePlanQuery>));
        var overviewFailureFactory = services.FirstOrDefault(d => d.ServiceType == typeof(IResultFailureFactory<Result<SeasonalCarePlanDetailResponse>>));
        var historyFailureFactory = services.FirstOrDefault(d => d.ServiceType == typeof(IResultFailureFactory<Result<PagedAdjustmentsResponse>>));

        var defaultHistoryQuery = new GetAdjustmentsHistoryQuery(_seasonId);
        string[] forbiddenIdentityNames =
        [
            "UserId", "CurrentUserId", "CustomerId", "OwnerId",
            "CreatedBy", "CreatedById", "ModifiedBy", "TenantId", "AccountId"
        ];

        var overviewProps = typeof(GetSeasonalCarePlanQuery).GetProperties().Select(p => p.Name).ToArray();
        var historyProps = typeof(GetAdjustmentsHistoryQuery).GetProperties().Select(p => p.Name).ToArray();
        string[] expectedOverviewProps = [nameof(GetSeasonalCarePlanQuery.CropSeasonId)];
        string[] expectedHistoryProps =
        [
            nameof(GetAdjustmentsHistoryQuery.CropSeasonId),
            nameof(GetAdjustmentsHistoryQuery.Limit),
            nameof(GetAdjustmentsHistoryQuery.Cursor)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(validatorDescriptor, Is.Not.Null);
            Assert.That(validatorDescriptor!.ImplementationType, Is.EqualTo(typeof(GetAdjustmentsHistoryQueryValidator)));
            Assert.That(overviewValidatorDescriptor, Is.Not.Null);
            Assert.That(overviewValidatorDescriptor!.ImplementationType, Is.EqualTo(typeof(GetSeasonalCarePlanQueryValidator)));
            Assert.That(overviewFailureFactory, Is.Not.Null);
            Assert.That(historyFailureFactory, Is.Not.Null);
            Assert.That(defaultHistoryQuery.Limit, Is.EqualTo(ICropSeasonQueries.DefaultHistoryLimit));
            Assert.That(defaultHistoryQuery.Cursor, Is.Null);
            Assert.That(overviewProps, Is.EquivalentTo(expectedOverviewProps));
            Assert.That(historyProps, Is.EquivalentTo(expectedHistoryProps));
            Assert.That(overviewProps.Intersect(forbiddenIdentityNames, StringComparer.Ordinal), Is.Empty);
            Assert.That(historyProps.Intersect(forbiddenIdentityNames, StringComparer.Ordinal), Is.Empty);
        });
    }

    [Test]
    public void ValidateOverview_EmptyAndValidCropSeasonId_EnforcesIdRequired()
    {
        var overviewValidator = new GetSeasonalCarePlanQueryValidator();

        var invalidResult = overviewValidator.TestValidate(new GetSeasonalCarePlanQuery(Guid.Empty));
        var validResult = overviewValidator.TestValidate(new GetSeasonalCarePlanQuery(_seasonId));

        invalidResult.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
        validResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task GetOverview_DirectCallWithEmptyCropSeasonId_ReturnsValidationErrorWithoutCallingPort()
    {
        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(Guid.Empty), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Error.Code, Is.EqualTo(ValidationErrorCodes.ValidationFailed));
            Assert.That(result.Error, Is.TypeOf<ValidationError>());
            var validationError = (ValidationError)result.Error;
            Assert.That(validationError.ValidationErrors, Has.Count.EqualTo(1));
            Assert.That(validationError.ValidationErrors[0].Field, Is.EqualTo("cropSeasonId"));
            Assert.That(validationError.ValidationErrors[0].Code, Is.EqualTo(CropSeasonValidationCodes.IdRequired));
            Assert.That(_queries.OverviewCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetOverview_MissingOrForeignSeason_ReturnsNotFound404()
    {
        _queries.OverviewResult = Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.NotFound(_seasonId));

        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_queries.LastOwnerId, Is.EqualTo(_ownerId));
            Assert.That(_queries.LastTodayVn, Is.EqualTo(_expectedVnDate));
            Assert.That(_queries.LastOverviewMaxLimit, Is.EqualTo(ICropSeasonQueries.OverviewExpectedCaresHardLimit));
            Assert.That(_timeProvider.ReadCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetOverview_SeasonWithoutCarePlan_ReturnsNoCarePlan404()
    {
        _queries.OverviewResult = Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.NoCarePlan);

        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.NoCarePlan));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NoCarePlanCode));
        });
    }

    [Test]
    public async Task GetOverview_WhenPortReturnsReadLimitExceeded_ReturnsConflict409()
    {
        _queries.OverviewResult = Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.CarePlanReadLimitExceeded);

        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.CarePlanReadLimitExceeded));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
    }

    [Test]
    public async Task GetOverview_WhenPortReturnsMoreThan200Items_FailsClosedWithConflict409()
    {
        var items = Enumerable.Range(0, ICropSeasonQueries.OverviewExpectedCaresHardLimit + 1)
            .Select(i => new SeasonalCarePlanExpectedCareItemResponse
            {
                ExpectedCareId = Guid.NewGuid(),
                CareActionId = Guid.NewGuid(),
                ActionName = $"Action {i}",
                ActionType = "Recurring",
                ExpectedDate = _expectedVnDate.AddDays(1),
                CycleIntervalDays = 7,
                IsOverdue = false
            })
            .ToArray();

        _queries.OverviewResult = Result.Success(CreateOverviewDto(_seasonId, items));

        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.CarePlanReadLimitExceeded));
        });
    }

    [Test]
    public async Task GetOverview_At200ItemsAndVietnamMidnight_ComputesIsOverdueUsingSingleUtcInstant()
    {
        var boundaryItems = Enumerable.Range(0, ICropSeasonQueries.OverviewExpectedCaresHardLimit)
            .Select(i => new SeasonalCarePlanExpectedCareItemResponse
            {
                ExpectedCareId = Guid.NewGuid(),
                CareActionId = Guid.NewGuid(),
                ActionName = $"Action {i}",
                ActionType = i == 1 ? "OneTime" : "Recurring",
                ExpectedDate = i switch
                {
                    0 => _expectedVnDate.AddDays(-1), // 2026-11-18 < 2026-11-19 VN -> overdue
                    1 => _expectedVnDate,             // 2026-11-19 == 2026-11-19 VN -> not overdue
                    _ => _expectedVnDate.AddDays(2)   // 2026-11-21 > 2026-11-19 VN -> not overdue
                },
                CycleIntervalDays = i == 1 ? null : 7,
                IsOverdue = false // intentionally stale from port to verify handler normalization
            })
            .ToArray();

        _queries.OverviewResult = Result.Success(CreateOverviewDto(_seasonId, boundaryItems));

        var handler = CreateOverviewHandler();
        var result = await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_timeProvider.ReadCount, Is.EqualTo(1));
            Assert.That(_queries.LastTodayVn, Is.EqualTo(_expectedVnDate));
            Assert.That(result.Value.ExpectedCares, Has.Count.EqualTo(ICropSeasonQueries.OverviewExpectedCaresHardLimit));
            Assert.That(result.Value.ExpectedCares[0].IsOverdue, Is.True);
            Assert.That(result.Value.ExpectedCares[1].IsOverdue, Is.False);
            Assert.That(result.Value.ExpectedCares[2].IsOverdue, Is.False);
        });
    }

    [Test]
    public void GetOverview_WhenCancelled_ThrowsOperationCanceledWithoutCallingPort()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = CreateOverviewHandler();

        Assert.Multiple(() =>
        {
            Assert.That(async () => await handler.Handle(new GetSeasonalCarePlanQuery(_seasonId), cts.Token),
                Throws.TypeOf<OperationCanceledException>());
            Assert.That(_queries.OverviewCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetHistory_MissingOrForeignAndNoCarePlan_ReturnsExpected404()
    {
        _queries.HistoryResult = Result.Failure<PagedAdjustmentsResponse>(CropSeasonErrors.NotFound(_seasonId));
        var handler = CreateHistoryHandler();

        var notFoundResult = await handler.Handle(new GetAdjustmentsHistoryQuery(_seasonId), CancellationToken.None);

        _queries.HistoryResult = Result.Failure<PagedAdjustmentsResponse>(CropSeasonErrors.NoCarePlan);

        var noCarePlanResult = await handler.Handle(new GetAdjustmentsHistoryQuery(_seasonId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(notFoundResult.IsFailure, Is.True);
            Assert.That(notFoundResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(notFoundResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(noCarePlanResult.IsFailure, Is.True);
            Assert.That(noCarePlanResult.Error, Is.EqualTo(CropSeasonErrors.NoCarePlan));
            Assert.That(noCarePlanResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(noCarePlanResult.Error.Code, Is.EqualTo(CropSeasonErrors.NoCarePlanCode));
        });
    }

    [Test]
    public async Task GetHistory_DirectCallWithInvalidCursorOrLimit_FailsClosedWithoutCallingPort()
    {
        var handler = CreateHistoryHandler();

        var badCursorResult = await handler.Handle(
            new GetAdjustmentsHistoryQuery(_seasonId, 20, "invalid-cursor"),
            CancellationToken.None);

        var blankCursorResult = await handler.Handle(
            new GetAdjustmentsHistoryQuery(_seasonId, 20, "   "),
            CancellationToken.None);

        var badLimitResult = await handler.Handle(
            new GetAdjustmentsHistoryQuery(_seasonId, 51, null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(badCursorResult.IsFailure, Is.True);
            Assert.That(badCursorResult.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(badCursorResult.Error.Code, Is.EqualTo(ValidationErrorCodes.ValidationFailed));
            Assert.That(((ValidationError)badCursorResult.Error).ValidationErrors[0].Code,
                Is.EqualTo(AdjustCarePlanValidationCodes.CursorInvalidFormat));

            Assert.That(blankCursorResult.IsFailure, Is.True);
            Assert.That(((ValidationError)blankCursorResult.Error).ValidationErrors[0].Code,
                Is.EqualTo(AdjustCarePlanValidationCodes.CursorInvalidFormat));

            Assert.That(badLimitResult.IsFailure, Is.True);
            Assert.That(((ValidationError)badLimitResult.Error).ValidationErrors[0].Code,
                Is.EqualTo(AdjustCarePlanValidationCodes.LimitOutOfRange));

            Assert.That(_queries.HistoryCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetHistory_ValidCursorAndPaginationContract_ForwardsDecodedCursorAndClearsNextCursorWhenNoMore()
    {
        var cursorDate = new DateOnly(2026, 11, 20);
        var cursorId = Guid.NewGuid();
        var token = AdjustmentHistoryCursor.Encode(cursorDate, cursorId);

        var item1 = CreateAdjustmentItem(new DateOnly(2026, 11, 19));
        var item2 = CreateAdjustmentItem(new DateOnly(2026, 11, 18));

        _queries.HistoryResult = Result.Success(new PagedAdjustmentsResponse
        {
            Items = [item1, item2],
            HasMore = false,
            NextCursor = "should-be-cleared-when-has-more-false"
        });

        var handler = CreateHistoryHandler();
        var noMoreResult = await handler.Handle(new GetAdjustmentsHistoryQuery(_seasonId, 15, token), CancellationToken.None);

        _queries.HistoryResult = Result.Success(new PagedAdjustmentsResponse
        {
            Items = [item1, item2],
            HasMore = true,
            NextCursor = null
        });

        var hasMoreResult = await handler.Handle(new GetAdjustmentsHistoryQuery(_seasonId, 2, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(noMoreResult.IsSuccess, Is.True);
            Assert.That(noMoreResult.Value.HasMore, Is.False);
            Assert.That(noMoreResult.Value.NextCursor, Is.Null);
            Assert.That(_queries.LastOwnerId, Is.EqualTo(_ownerId));
            Assert.That(_queries.LastHistoryLimit, Is.EqualTo(2));
            Assert.That(_queries.CapturedHistoryLimits[0], Is.EqualTo(15));
            Assert.That(_queries.CapturedCursors[0], Is.EqualTo(new AdjustmentHistoryCursor(cursorDate, cursorId)));
            Assert.That(_queries.CapturedCursors[1], Is.Null);

            Assert.That(hasMoreResult.IsSuccess, Is.True);
            Assert.That(hasMoreResult.Value.HasMore, Is.True);
            Assert.That(hasMoreResult.Value.NextCursor,
                Is.EqualTo(AdjustmentHistoryCursor.Encode(item2.EffectiveDate, item2.AdjustmentId)));
        });
    }

    [Test]
    public void GetHistory_WhenCancelled_ThrowsOperationCanceledWithoutCallingPort()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = CreateHistoryHandler();

        Assert.Multiple(() =>
        {
            Assert.That(async () => await handler.Handle(new GetAdjustmentsHistoryQuery(_seasonId), cts.Token),
                Throws.TypeOf<OperationCanceledException>());
            Assert.That(_queries.HistoryCallCount, Is.EqualTo(0));
        });
    }

    private GetSeasonalCarePlanQueryHandler CreateOverviewHandler()
        => new(_queries, new FakeCurrentUser(_ownerId), _timeProvider);

    private GetAdjustmentsHistoryQueryHandler CreateHistoryHandler()
        => new(_queries, new FakeCurrentUser(_ownerId));

    private static SeasonalCarePlanDetailResponse CreateOverviewDto(
        Guid seasonId,
        IReadOnlyList<SeasonalCarePlanExpectedCareItemResponse> expectedCares) => new()
        {
            CropSeasonId = seasonId,
            SeasonName = "Pomelo 2026",
            SeasonStatus = "Active",
            AppliedLifecycleVersion = 1,
            CreatedDate = new DateOnly(2026, 10, 1),
            ActiveStage = new SeasonalCarePlanActiveStageResponse
            {
                StageId = Guid.NewGuid(),
                StageName = "Flowering",
                StartDate = new DateOnly(2026, 10, 1),
                ExpectedReviewDate = new DateOnly(2026, 12, 15)
            },
            ExpectedCares = expectedCares,
            RowVersion = Convert.ToBase64String([0, 0, 0, 0, 0, 0, 1, 2])
        };

    private static CarePlanAdjustmentResponse CreateAdjustmentItem(DateOnly effectiveDate) => new()
    {
        AdjustmentId = Guid.NewGuid(),
        CareActionId = Guid.NewGuid(),
        TargetStageId = Guid.NewGuid(),
        OriginalRule = "Water every 7 days",
        AdjustedRule = "Water every 3 days",
        Reason = "Hot dry spell",
        EffectiveDate = effectiveDate,
        NewCycleIntervalDays = 3,
        NewOneTimeDate = null,
        Status = "Applied",
        AppliedAt = new DateTimeOffset(2026, 11, 20, 7, 15, 0, TimeSpan.Zero),
        AppliedExpectedDate = effectiveDate.AddDays(-2),
        AnchorVerifiedDate = effectiveDate.AddDays(-5),
        CreatedAt = new DateTimeOffset(2026, 11, 17, 8, 30, 0, TimeSpan.Zero)
    };

    private sealed class FakeSeasonalCarePlanQueries : ICropSeasonQueries
    {
        public Result<SeasonalCarePlanDetailResponse>? OverviewResult { get; set; }
        public Result<PagedAdjustmentsResponse>? HistoryResult { get; set; }
        public int OverviewCallCount { get; private set; }
        public int HistoryCallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public DateOnly LastTodayVn { get; private set; }
        public int LastOverviewMaxLimit { get; private set; }
        public int LastHistoryLimit { get; private set; }
        public List<int> CapturedHistoryLimits { get; } = [];
        public List<AdjustmentHistoryCursor?> CapturedCursors { get; } = [];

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

        public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
            Guid cropSeasonId,
            Guid ownerId,
            DateOnly todayVn,
            int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            OverviewCallCount++;
            LastOwnerId = ownerId;
            LastTodayVn = todayVn;
            LastOverviewMaxLimit = maxExpectedCares;
            return Task.FromResult(OverviewResult ?? Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.NotFound(cropSeasonId)));
        }

        public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
            Guid cropSeasonId,
            Guid ownerId,
            int limit,
            AdjustmentHistoryCursor? cursor,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            HistoryCallCount++;
            LastOwnerId = ownerId;
            LastHistoryLimit = limit;
            CapturedHistoryLimits.Add(limit);
            CapturedCursors.Add(cursor);
            return Task.FromResult(HistoryResult ?? Result.Failure<PagedAdjustmentsResponse>(CropSeasonErrors.NotFound(cropSeasonId)));
        }
    }
}
