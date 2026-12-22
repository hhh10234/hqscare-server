using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class GetOrchardBoundaryTests
{
    [Test]
    public async Task Handler_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetOrchardBoundaryQueryHandler(queries, currentUser);

        var result = await handler.Handle(new GetOrchardBoundaryQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardBelongsToOwner_ShouldReturnBoundaryDto()
    {
        var orchardId = Guid.NewGuid();
        var expectedDto = new BoundaryResponse(orchardId, null, "AAAAAA==");
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            BoundaryResponse = expectedDto
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetOrchardBoundaryQueryHandler(queries, currentUser);

        var result = await handler.Handle(new GetOrchardBoundaryQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.RowVersion, Is.EqualTo("AAAAAA=="));
        });
    }
}
