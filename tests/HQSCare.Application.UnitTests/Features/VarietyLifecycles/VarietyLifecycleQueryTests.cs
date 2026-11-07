using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class VarietyLifecycleQueryTests
{
    private FakeVarietyLifecycleQueries _queries = null!;
    private Guid _ownerId;

    [SetUp]
    public void SetUp()
    {
        _queries = new FakeVarietyLifecycleQueries();
        _ownerId = Guid.NewGuid();
    }

    [Test]
    public async Task GetDetail_WhenNotFound_ReturnsNotFound()
    {
        _queries.DetailByIdResult = null;
        var handler = new GetVarietyLifecycleDetailQueryHandler(_queries, new FakeCurrentUser(_ownerId));

        var result = await handler.Handle(new GetVarietyLifecycleDetailQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task GetDetail_WhenFound_ReturnsSuccess()
    {
        var id = Guid.NewGuid();
        _queries.DetailByIdResult = new VarietyLifecycleDetailDto(() => "AQIDBAUGBwg=")
        {
            Id = id,
            MemberOrchardId = Guid.NewGuid(),
            VarietyId = Guid.NewGuid(),
            VarietyName = "Mango",
            FruitTypeName = "Fruit",
            Version = 1,
            EffectiveDate = new DateOnly(2026, 11, 7),
            IsCurrent = true,
            Stages = []
        };

        var handler = new GetVarietyLifecycleDetailQueryHandler(_queries, new FakeCurrentUser(_ownerId));
        var result = await handler.Handle(new GetVarietyLifecycleDetailQuery(id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Id, Is.EqualTo(id));
    }

    [Test]
    public async Task GetCurrentByVariety_WhenNotFound_ReturnsNotFound()
    {
        _queries.CurrentByVarietyResult = null;
        var handler = new GetVarietyLifecycleByVarietyQueryHandler(_queries, new FakeCurrentUser(_ownerId));

        var result = await handler.Handle(new GetVarietyLifecycleByVarietyQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task GetCurrentByVariety_WhenFound_ReturnsSuccess()
    {
        var varietyId = Guid.NewGuid();
        _queries.CurrentByVarietyResult = new VarietyLifecycleDetailDto(() => "AQIDBAUGBwg=")
        {
            Id = Guid.NewGuid(),
            MemberOrchardId = Guid.NewGuid(),
            VarietyId = varietyId,
            VarietyName = "Mango",
            FruitTypeName = "Fruit",
            Version = 1,
            EffectiveDate = new DateOnly(2026, 11, 7),
            IsCurrent = true,
            Stages = []
        };

        var handler = new GetVarietyLifecycleByVarietyQueryHandler(_queries, new FakeCurrentUser(_ownerId));
        var result = await handler.Handle(new GetVarietyLifecycleByVarietyQuery(varietyId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.VarietyId, Is.EqualTo(varietyId));
    }

    [Test]
    public async Task GetPaged_ReturnsPaginatedList()
    {
        var items = new List<VarietyLifecycleSummaryDto>
        {
            new()
            {
                Id = Guid.NewGuid(),
                VarietyId = Guid.NewGuid(),
                VarietyName = "Mango",
                FruitTypeName = "Fruit",
                CurrentVersion = 1,
                EffectiveDate = new DateOnly(2026, 11, 7),
                StageCount = 3,
                RowVersion = "AQIDBAUGBwg="
            }
        };

        _queries.PagedSummaryResult = new PaginatedList<VarietyLifecycleSummaryDto>(items, 1, 1, 20);

        var handler = new GetVarietyLifecyclesPagedQueryHandler(_queries, new FakeCurrentUser(_ownerId));
        var result = await handler.Handle(new GetVarietyLifecyclesPagedQuery(null, 1, 20), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
    }

    [Test]
    public async Task GetVersions_WhenLifecycleNotFound_ReturnsNotFound()
    {
        _queries.VersionsResult = null;
        var handler = new GetVarietyLifecycleVersionsQueryHandler(_queries, new FakeCurrentUser(_ownerId));

        var result = await handler.Handle(new GetVarietyLifecycleVersionsQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
    }

    [Test]
    public async Task GetVersions_WhenFound_ReturnsVersionList()
    {
        var id = Guid.NewGuid();
        _queries.VersionsResult =
        [
            new VarietyLifecycleVersionDto
            {
                Id = id,
                Version = 2,
                EffectiveDate = new DateOnly(2026, 11, 7),
                IsCurrent = true,
                CreatedAt = DateTimeOffset.UtcNow
            },
            new VarietyLifecycleVersionDto
            {
                Id = Guid.NewGuid(),
                Version = 1,
                EffectiveDate = new DateOnly(2026, 1, 1),
                IsCurrent = false,
                CreatedAt = DateTimeOffset.UtcNow.AddMonths(-10)
            }
        ];

        var handler = new GetVarietyLifecycleVersionsQueryHandler(_queries, new FakeCurrentUser(_ownerId));
        var result = await handler.Handle(new GetVarietyLifecycleVersionsQuery(id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Has.Count.EqualTo(2));
    }

    [Test]
    public void PagedQueryValidator_PageNumberLessThanOne_ReturnsError()
    {
        var validator = new GetVarietyLifecyclesPagedQueryValidator();
        var result = validator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 0, PageSize: 20));

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [Test]
    public void PagedQueryValidator_PageSizeOutOfRange_ReturnsError()
    {
        var validator = new GetVarietyLifecyclesPagedQueryValidator();
        var resultLow = validator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 0));
        resultLow.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);

        var resultHigh = validator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 101));
        resultHigh.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void DetailQueryValidator_EmptyId_ReturnsIdRequired()
    {
        var validator = new GetVarietyLifecycleDetailQueryValidator();
        var result = validator.TestValidate(new GetVarietyLifecycleDetailQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
    }

    [Test]
    public void ByVarietyQueryValidator_EmptyVarietyId_ReturnsVarietyIdRequired()
    {
        var validator = new GetVarietyLifecycleByVarietyQueryValidator();
        var result = validator.TestValidate(new GetVarietyLifecycleByVarietyQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void VersionsQueryValidator_EmptyId_ReturnsIdRequired()
    {
        var validator = new GetVarietyLifecycleVersionsQueryValidator();
        var result = validator.TestValidate(new GetVarietyLifecycleVersionsQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
    }
}
