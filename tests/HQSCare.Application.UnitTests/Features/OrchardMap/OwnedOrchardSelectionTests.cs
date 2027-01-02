using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.Features.OrchardMap.Validation;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public sealed class OwnedOrchardSelectionTests
{
    private static readonly GeoJsonPolygon _boundary = new(
        "Polygon", [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private FakeOrchardMapQueries _queries = null!;
    private Guid _ownerId;
    private Guid _firstId;
    private Guid _secondId;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _firstId = Guid.NewGuid();
        _secondId = Guid.NewGuid();
        _queries = new FakeOrchardMapQueries();
        _queries.OrchardsByOwnerId[_ownerId] = Header(_firstId, "Bac Giang");
        _queries.AdditionalOrchards.Add((_ownerId, Header(_secondId, "Bac Ninh")));
    }

    [Test]
    public async Task Map_WithoutSelectionWhenOwnerHasTwoOrchards_RejectsBeforeReadingLayers()
    {
        var result = await MapHandler().Handle(MapQuery(null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.SelectionRequired));
            Assert.That(_queries.GetMapLayersCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Search_WithoutSelectionWhenOwnerHasTwoOrchards_RejectsBeforeSearching()
    {
        var result = await SearchHandler().Handle(SearchQuery(null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.SelectionRequired));
            Assert.That(_queries.SearchCallCount, Is.Zero);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Map_ExplicitOwnedOrchard_ReadsOnlySelectedOrchard(bool selectSecond)
    {
        var selected = selectSecond ? _secondId : _firstId;
        var result = await MapHandler().Handle(MapQuery(selected), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.OrchardId, Is.EqualTo(selected));
            Assert.That(result.Value.OrchardName, Is.EqualTo(selectSecond ? "Bac Ninh" : "Bac Giang"));
            Assert.That(_queries.LastOrchardId, Is.EqualTo(selected));
            Assert.That(_queries.GetMapLayersCallCount, Is.EqualTo(1));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Search_ExplicitOwnedOrchard_SearchesOnlySelectedOrchard(bool selectSecond)
    {
        var selected = selectSecond ? _secondId : _firstId;
        var result = await SearchHandler().Handle(SearchQuery(selected), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.LastSearchOrchardId, Is.EqualTo(selected));
            Assert.That(_queries.SearchCallCount, Is.EqualTo(1));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExplicitForeignOrMissingOrchard_ReturnsNotFoundWithoutReadingChildren(bool foreignExists)
    {
        var target = Guid.NewGuid();
        if (foreignExists)
        {
            _queries.AdditionalOrchards.Add((Guid.NewGuid(), Header(target, "Other owner")));
        }

        var map = await MapHandler().Handle(MapQuery(target), CancellationToken.None);
        var search = await SearchHandler().Handle(SearchQuery(target), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(map.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(search.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(_queries.GetMapLayersCallCount, Is.Zero);
            Assert.That(_queries.SearchCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task LegacySingleOrchardRequest_RemainsCompatible()
    {
        _queries.AdditionalOrchards.Clear();

        var map = await MapHandler().Handle(MapQuery(null), CancellationToken.None);
        var search = await SearchHandler().Handle(SearchQuery(null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(map.IsSuccess, Is.True);
            Assert.That(search.IsSuccess, Is.True);
            Assert.That(_queries.LastOrchardId, Is.EqualTo(_firstId));
            Assert.That(_queries.LastSearchOrchardId, Is.EqualTo(_firstId));
        });
    }

    [Test]
    public void EmptyOrchardId_IsInvalidInsteadOfFallingBackToLegacySelection()
    {
        var map = new GetOrchardMapQueryValidator().Validate(MapQuery(Guid.Empty));
        var search = new SearchOrchardObjectsQueryValidator().Validate(SearchQuery(Guid.Empty));

        Assert.Multiple(() =>
        {
            Assert.That(map.Errors.Select(e => e.ErrorCode),
                Is.EqualTo(new[] { OrchardMapValidationCodes.OrchardIdInvalidValue }));
            Assert.That(search.Errors.Select(e => e.ErrorCode),
                Is.EqualTo(new[] { OrchardMapValidationCodes.OrchardIdInvalidValue }));
        });
    }

    private GetOrchardMapQueryHandler MapHandler() =>
        TestHandlerFactory.Create<GetOrchardMapQueryHandler>(Provider());

    private SearchOrchardObjectsQueryHandler SearchHandler() =>
        TestHandlerFactory.Create<SearchOrchardObjectsQueryHandler>(Provider());

    private TestServiceProvider Provider()
    {
        var provider = new TestServiceProvider();
        provider.Register<IOrchardMapQueries>(_queries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        provider.Register<TimeProvider>(TimeProvider.System);
        return provider;
    }

    private static OrchardMapHeaderResponse Header(Guid id, string name) =>
        new(id, name, OrchardStatus.Active, _boundary);

    private static GetOrchardMapQuery MapQuery(Guid? orchardId) => new(null, null, null, null, null, orchardId);

    private static SearchOrchardObjectsQuery SearchQuery(Guid? orchardId) =>
        new("ROW", null, null, null, null, null, OrchardId: orchardId);
}
