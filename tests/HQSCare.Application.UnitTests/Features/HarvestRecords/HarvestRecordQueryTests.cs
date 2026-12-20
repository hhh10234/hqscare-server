using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;
using HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.HarvestRecords.Validation;

namespace HQSCare.Application.UnitTests.Features.HarvestRecords;

[TestFixture]
public class HarvestRecordQueryTests
{
    private Guid _ownerId;
    private Guid _cropSeasonId;
    private FakeCurrentUser _currentUser = null!;
    private FakeSeasonQueries _seasonQueries = null!;
    private FakeRecordQueries _recordQueries = null!;

    private GetHarvestRecordsQueryHandler _listHandler = null!;
    private GetHarvestRecordQueryHandler _detailHandler = null!;
    private GetHarvestRecordsQueryValidator _listValidator = null!;
    private GetHarvestRecordQueryValidator _detailValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _cropSeasonId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _seasonQueries = new FakeSeasonQueries { OwnerId = _ownerId };
        _recordQueries = new FakeRecordQueries();

        _listHandler = new GetHarvestRecordsQueryHandler(_seasonQueries, _recordQueries, _currentUser);
        _detailHandler = new GetHarvestRecordQueryHandler(_seasonQueries, _recordQueries, _currentUser);
        _listValidator = new GetHarvestRecordsQueryValidator();
        _detailValidator = new GetHarvestRecordQueryValidator();
    }

    private static HarvestRecordResponse CreateSampleDto(Guid seasonId) =>
        new(
            Guid.NewGuid(),
            seasonId,
            Guid.NewGuid(),
            new DateOnly(2026, 11, 20),
            Guid.NewGuid(),
            "KG",
            "Kilogram",
            5m,
            5m,
            null,
            0m,
            null,
            false,
            new byte[8],
            []);

    [Test]
    public async Task GetList_OwnerMatches_ReturnsPageFromQueries()
    {
        var sampleDto = CreateSampleDto(_cropSeasonId);
        _recordQueries.Page = new PaginatedList<HarvestRecordResponse>([sampleDto], 1, 2, 30);

        var query = new GetHarvestRecordsQuery(_cropSeasonId, 2, 30);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(_recordQueries.Page));
            Assert.That(_recordQueries.LastPageNumber, Is.EqualTo(2));
            Assert.That(_recordQueries.LastPageSize, Is.EqualTo(30));
            Assert.That(_recordQueries.LastCropSeasonId, Is.EqualTo(_cropSeasonId));
            Assert.That(_recordQueries.ListCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetList_SeasonNotFound_ReturnsCropSeasonNotFound()
    {
        _seasonQueries.OwnerId = null;
        var query = new GetHarvestRecordsQuery(_cropSeasonId, 1, 20);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_recordQueries.ListCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetList_SeasonOfAnotherOwner_ReturnsCropSeasonNotFound()
    {
        _seasonQueries.OwnerId = Guid.NewGuid();
        var query = new GetHarvestRecordsQuery(_cropSeasonId, 1, 20);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_recordQueries.ListCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetById_OwnerMatches_ReturnsRecord()
    {
        var sampleDto = CreateSampleDto(_cropSeasonId);
        _recordQueries.Record = sampleDto;

        var query = new GetHarvestRecordQuery(_cropSeasonId, sampleDto.Id);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(sampleDto));
            Assert.That(_recordQueries.LastCropSeasonId, Is.EqualTo(_cropSeasonId));
            Assert.That(_recordQueries.LastHarvestRecordId, Is.EqualTo(sampleDto.Id));
            Assert.That(_recordQueries.DetailCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetById_RecordMissing_ReturnsHarvestRecordNotFound()
    {
        _recordQueries.Record = null;
        var harvestRecordId = Guid.NewGuid();
        var query = new GetHarvestRecordQuery(_cropSeasonId, harvestRecordId);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.NotFoundCode));
            Assert.That(_recordQueries.DetailCallCount, Is.EqualTo(1));
            Assert.That(_recordQueries.LastCropSeasonId, Is.EqualTo(_cropSeasonId));
            Assert.That(_recordQueries.LastHarvestRecordId, Is.EqualTo(harvestRecordId));
        });
    }

    [Test]
    public async Task GetById_SeasonOfAnotherOwner_ReturnsCropSeasonNotFound()
    {
        _seasonQueries.OwnerId = Guid.NewGuid();
        var query = new GetHarvestRecordQuery(_cropSeasonId, Guid.NewGuid());
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_recordQueries.DetailCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public void ListValidator_ValidQuery_HasNoErrors()
    {
        var query = new GetHarvestRecordsQuery(Guid.NewGuid(), 1, 20);
        var result = _listValidator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void ListValidator_EmptyCropSeasonId_HasRequiredCode()
    {
        var query = new GetHarvestRecordsQuery(Guid.Empty, 1, 20);
        var result = _listValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public void ListValidator_PageNumberZero_HasOutOfRangeCode()
    {
        var query = new GetHarvestRecordsQuery(Guid.NewGuid(), 0, 20);
        var result = _listValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0, true)]
    [TestCase(1, false)]
    [TestCase(100, false)]
    [TestCase(101, true)]
    public void ListValidator_PageSizeBounds_AreEnforced(int pageSize, bool shouldHaveError)
    {
        var query = new GetHarvestRecordsQuery(Guid.NewGuid(), 1, pageSize);
        var result = _listValidator.TestValidate(query);

        if (shouldHaveError)
        {
            result.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        }
        else
        {
            result.ShouldNotHaveValidationErrorFor(x => x.PageSize);
        }
    }

    [Test]
    public void ListValidator_PageOffsetOverflow_HasOutOfRangeCode()
    {
        var query = new GetHarvestRecordsQuery(Guid.NewGuid(), int.MaxValue, 100);
        var result = _listValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [Test]
    public void DetailValidator_EmptyIds_HaveRequiredCodes()
    {
        var query = new GetHarvestRecordQuery(Guid.Empty, Guid.Empty);
        var result = _detailValidator.TestValidate(query);

        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
                .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired);
            result.ShouldHaveValidationErrorFor(x => x.HarvestRecordId)
                .WithErrorCode(HarvestRecordValidationCodes.IdRequired);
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

    private sealed class FakeRecordQueries : IHarvestRecordQueries
    {
        public PaginatedList<HarvestRecordResponse> Page { get; set; } = new([], 0, 1, 20);
        public HarvestRecordResponse? Record { get; set; }
        public int ListCallCount { get; private set; }
        public int DetailCallCount { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public Guid LastCropSeasonId { get; private set; }
        public Guid LastHarvestRecordId { get; private set; }

        public Task<PaginatedList<HarvestRecordResponse>> GetListAsync(
            Guid cropSeasonId,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
        {
            ListCallCount++;
            LastCropSeasonId = cropSeasonId;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            return Task.FromResult(Page);
        }

        public Task<HarvestRecordResponse?> GetByIdAsync(
            Guid cropSeasonId,
            Guid harvestRecordId,
            CancellationToken ct = default)
        {
            DetailCallCount++;
            LastCropSeasonId = cropSeasonId;
            LastHarvestRecordId = harvestRecordId;
            return Task.FromResult(Record);
        }
    }
}
