using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetZoneNameOptions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class GetZoneNameOptionsTests
{
    [Test]
    public async Task Handle_WhenOwned_ForwardsNameAndPagingAndReturnsOptions()
    {
        var orchardId = Guid.NewGuid();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var zone = new ZoneNameOptionResponse(Guid.NewGuid(), orchardId, "North Zone", new GeoJsonPolygon("Polygon", []), "token");
        var queries = new FakeOrchardQueries
        {
            ZoneNameOptionsResponse = new PaginatedList<ZoneNameOptionResponse>([zone], 11, 2, 10)
        };
        var handler = new GetZoneNameOptionsQueryHandler(queries, actor);
        using var cancellation = new CancellationTokenSource();

        var result = await handler.Handle(new GetZoneNameOptionsQuery(orchardId, "  North  ", 2, 10), cancellation.Token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(actor.Id));
            Assert.That(queries.LastZoneNameOptionsRequest, Is.EqualTo((orchardId, actor.Id, "North", 2, 10, cancellation.Token)));
            Assert.That(result.Value.Items, Is.EqualTo(new[] { zone }));
            Assert.That(result.Value.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(11));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardUnavailable_ReturnsNotFoundWithoutReadingOptions()
    {
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var handler = new GetZoneNameOptionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetZoneNameOptionsQuery(orchardId, null, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
            Assert.That(queries.LastZoneNameOptionsRequest, Is.Null);
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public async Task Handle_WhenNameOmitted_ReturnsEmptyPageWithoutNameFilter(string? searchTerm)
    {
        var queries = new FakeOrchardQueries();
        var handler = new GetZoneNameOptionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetZoneNameOptionsQuery(Guid.NewGuid(), searchTerm, 1, 10), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.LastZoneNameOptionsRequest, Is.Not.Null);
            Assert.That(queries.LastZoneNameOptionsRequest?.SearchTerm, Is.Null);
            Assert.That(result.Value.Items, Is.Empty);
        });
    }

    [Test]
    public void Validate_WhenOrchardMissingAndSearchTooLong_UsesFieldErrorCodes()
    {
        var result = new GetZoneNameOptionsQueryValidator().TestValidate(
            new GetZoneNameOptionsQuery(Guid.Empty, new string('a', 101), 1, 10));

        result.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm).WithErrorCode(CommonValidationCodes.SearchTermTooLong);
    }

    [TestCase(0, 10, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(int.MaxValue, 100, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(1, 0, CommonValidationCodes.PageSizeOutOfRange)]
    [TestCase(1, 101, CommonValidationCodes.PageSizeOutOfRange)]
    public void Validate_WhenPageInvalid_UsesPagingErrorCode(int pageNumber, int pageSize, string expectedCode)
    {
        var result = new GetZoneNameOptionsQueryValidator().TestValidate(
            new GetZoneNameOptionsQuery(Guid.NewGuid(), null, pageNumber, pageSize));

        Assert.That(result.Errors.Select(error => error.ErrorCode), Does.Contain(expectedCode));
    }

    [Test]
    public void Validate_WhenAtLengthAndPageSizeLimits_Passes()
    {
        new GetZoneNameOptionsQueryValidator().TestValidate(
            new GetZoneNameOptionsQuery(Guid.NewGuid(), new string('a', 100), 1, 100))
            .ShouldNotHaveAnyValidationErrors();
    }
}
