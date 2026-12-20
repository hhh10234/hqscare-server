using FluentValidation.TestHelper;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.SeasonProductionSummaries.Validation;

namespace HQSCare.Application.UnitTests.Features.SeasonProductionSummaries;

[TestFixture]
public class SeasonProductionSummaryTests
{
    private GetSeasonProductionSummaryPreviewQueryValidator _previewValidator = null!;
    private PublishSeasonProductionSummaryCommandValidator _publishValidator = null!;
    private GetPublishedSeasonProductionSummaryQueryValidator _getPublishedValidator = null!;
    private FakeSummaryQueries _queries = null!;
    private FakeSummaryPublisher _publisher = null!;
    private Guid _userId;
    private Guid _cropSeasonId;
    private FakeCurrentUser _ownerUser = null!;
    private FakeCurrentUser _htxUser = null!;

    [SetUp]
    public void SetUp()
    {
        _previewValidator = new GetSeasonProductionSummaryPreviewQueryValidator();
        _publishValidator = new PublishSeasonProductionSummaryCommandValidator();
        _getPublishedValidator = new GetPublishedSeasonProductionSummaryQueryValidator();
        _queries = new FakeSummaryQueries();
        _publisher = new FakeSummaryPublisher();
        _userId = Guid.NewGuid();
        _cropSeasonId = Guid.NewGuid();
        _ownerUser = new FakeCurrentUser(_userId, roles: [Roles.OrchardOwner]);
        _htxUser = new FakeCurrentUser(Guid.NewGuid(), roles: [Roles.CooperativeRepresentative]);
    }

    [Test]
    public void PreviewValidator_EmptySeasonId_ShouldHaveValidationError()
    {
        var query = new GetSeasonProductionSummaryPreviewQuery(Guid.Empty);
        var result = _previewValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public void PublishValidator_EmptySeasonId_ShouldHaveValidationError()
    {
        var command = new PublishSeasonProductionSummaryCommand(Guid.Empty);
        var result = _publishValidator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public void GetPublishedValidator_EmptySeasonId_ShouldHaveValidationError()
    {
        var query = new GetPublishedSeasonProductionSummaryQuery(Guid.Empty);
        var result = _getPublishedValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public async Task GetPreview_ForeignSeason_ShouldReturnCropSeasonNotFound()
    {
        _queries.OwnerIdToReturn = Guid.NewGuid(); // Foreign owner
        var handler = new GetSeasonProductionSummaryPreviewQueryHandler(_queries, _ownerUser);

        var result = await handler.Handle(
            new GetSeasonProductionSummaryPreviewQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task GetPreview_AlreadyPublished_ShouldReturnAlreadyPublishedError()
    {
        _queries.OwnerIdToReturn = _userId;
        _queries.IsPublishedToReturn = true;
        var handler = new GetSeasonProductionSummaryPreviewQueryHandler(_queries, _ownerUser);

        var result = await handler.Handle(
            new GetSeasonProductionSummaryPreviewQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.AlreadyPublishedCode));
    }

    [Test]
    public async Task GetPreview_NoHarvestRecords_ShouldReturnNoHarvestRecordsError()
    {
        _queries.OwnerIdToReturn = _userId;
        _queries.IsPublishedToReturn = false;
        _queries.PreviewDtoToReturn = new SeasonProductionSummaryPreviewResponse(
            _cropSeasonId, "Season 2026", Guid.NewGuid(), "Zone 1", Guid.NewGuid(), "Orchard 1", 0m, 0, []);

        var handler = new GetSeasonProductionSummaryPreviewQueryHandler(_queries, _ownerUser);
        var result = await handler.Handle(
            new GetSeasonProductionSummaryPreviewQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.NoHarvestRecordsCode));
    }

    [Test]
    public async Task GetPreview_Success_ShouldReturnPreviewDto()
    {
        _queries.OwnerIdToReturn = _userId;
        _queries.IsPublishedToReturn = false;
        _queries.PreviewDtoToReturn = new SeasonProductionSummaryPreviewResponse(
            _cropSeasonId, "Season 2026", Guid.NewGuid(), "Zone 1", Guid.NewGuid(), "Orchard 1", 12500.5m, 8,
            [new SeasonProductionSummaryPreviewGradeResponse(Guid.NewGuid(), "Grade A", 10000m, 80m)]);

        var handler = new GetSeasonProductionSummaryPreviewQueryHandler(_queries, _ownerUser);
        var result = await handler.Handle(
            new GetSeasonProductionSummaryPreviewQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.TotalYield, Is.EqualTo(12500.5m));
        Assert.That(result.Value.HarvestRecordsCount, Is.EqualTo(8));
    }

    [Test]
    public async Task Publish_DelegatesToPublisher_ShouldReturnPublisherResult()
    {
        var expectedDto = new SeasonProductionSummaryResponse(
            Guid.NewGuid(), _cropSeasonId, "Season 2026", Guid.NewGuid(), "Zone 1", Guid.NewGuid(), "Orchard 1", 12500.5m,
            new DateOnly(2026, 11, 5), DateTimeOffset.UtcNow, _userId, true, []);

        _publisher.ResultToReturn = Result.Success(expectedDto);

        var handler = new PublishSeasonProductionSummaryCommandHandler(_publisher, _ownerUser);
        var result = await handler.Handle(
            new PublishSeasonProductionSummaryCommand(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.CropSeasonId, Is.EqualTo(_cropSeasonId));
        Assert.That(_publisher.LastCropSeasonId, Is.EqualTo(_cropSeasonId));
        Assert.That(_publisher.LastUserId, Is.EqualTo(_userId));
    }

    [Test]
    public async Task GetPublished_AsOwner_ForeignSeason_ShouldReturnCropSeasonNotFound()
    {
        _queries.OwnerIdToReturn = Guid.NewGuid(); // Foreign owner
        var handler = new GetPublishedSeasonProductionSummaryQueryHandler(_queries, _ownerUser);

        var result = await handler.Handle(
            new GetPublishedSeasonProductionSummaryQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task GetPublished_SummaryNotFound_ShouldReturnSummaryNotFound()
    {
        _queries.OwnerIdToReturn = _userId;
        _queries.PublishedSummaryToReturn = null;
        var handler = new GetPublishedSeasonProductionSummaryQueryHandler(_queries, _ownerUser);

        var result = await handler.Handle(
            new GetPublishedSeasonProductionSummaryQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.NotFoundCode));
    }

    [Test]
    public async Task GetPublished_AsHtx_Success_ShouldReturnSummaryDto()
    {
        var expectedDto = new SeasonProductionSummaryResponse(
            Guid.NewGuid(), _cropSeasonId, "Season 2026", Guid.NewGuid(), "Zone 1", Guid.NewGuid(), "Orchard 1", 12500.5m,
            new DateOnly(2026, 11, 5), DateTimeOffset.UtcNow, _userId, true, []);

        _queries.PublishedSummaryToReturn = expectedDto;
        var handler = new GetPublishedSeasonProductionSummaryQueryHandler(_queries, _htxUser);

        var result = await handler.Handle(
            new GetPublishedSeasonProductionSummaryQuery(_cropSeasonId),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.TotalYield, Is.EqualTo(12500.5m));
    }

    private sealed class FakeSummaryQueries : ISeasonProductionSummaryQueries
    {
        public Guid? OwnerIdToReturn { get; set; }
        public bool IsPublishedToReturn { get; set; }
        public SeasonProductionSummaryPreviewResponse? PreviewDtoToReturn { get; set; }
        public SeasonProductionSummaryResponse? PublishedSummaryToReturn { get; set; }

        public Task<Guid?> GetOrchardOwnerIdByCropSeasonAsync(Guid cropSeasonId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(OwnerIdToReturn);
        }

        public Task<bool> IsPublishedAsync(Guid cropSeasonId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(IsPublishedToReturn);
        }

        public Task<SeasonProductionSummaryPreviewResponse?> GetPreviewAsync(Guid cropSeasonId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PreviewDtoToReturn);
        }

        public Task<SeasonProductionSummaryResponse?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PublishedSummaryToReturn);
        }
    }

    private sealed class FakeSummaryPublisher : ISeasonProductionSummaryPublisher
    {
        public Result<SeasonProductionSummaryResponse> ResultToReturn { get; set; } = null!;
        public Guid LastCropSeasonId { get; private set; }
        public Guid LastUserId { get; private set; }

        public Task<Result<SeasonProductionSummaryResponse>> PublishAsync(
            Guid cropSeasonId, Guid currentUserId, CancellationToken cancellationToken = default)
        {
            LastCropSeasonId = cropSeasonId;
            LastUserId = currentUserId;
            return Task.FromResult(ResultToReturn);
        }
    }
}
