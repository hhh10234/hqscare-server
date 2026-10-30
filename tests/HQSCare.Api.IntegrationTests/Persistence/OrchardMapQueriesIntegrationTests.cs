using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class OrchardMapQueriesIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    private async Task<Guid> SeedOwnerAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return await TestAuthHelpers.SeedUserAsync(
            _factory, $"map_owner_{unique}", $"map_owner_{unique}@hqscare.com", "StrongPassword123!");
    }

    private async Task<Guid> SeedOrchardAsync(Guid ownerId, Polygon? boundary)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create($"MAP-{Guid.NewGuid():N}"[..10], "Map Orchard", "Map Address", ownerId: ownerId);
        if (boundary is not null)
        {
            var result = orchard.UpdateBoundary(boundary);
            Assert.That(result.IsSuccess, Is.True, "Test boundary must be valid.");
        }

        await db.MemberOrchards.AddAsync(orchard);
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();
        return await queries.GetOrchardByOwnerIdAsync(ownerId);
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenOwnerHasOrchard_ReturnsHeaderWithBoundary()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.12, 10.34, 106.56, 10.78));

        var header = await GetOrchardByOwnerIdAsync(ownerId);

        Assert.That(header, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(header!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(header.OrchardName, Is.EqualTo("Map Orchard"));
            Assert.That(header.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(header.Boundary, Is.Not.Null);
            Assert.That(header.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(header.Boundary.Coordinates, Has.Count.EqualTo(1));
            Assert.That(header.Boundary.Coordinates[0], Has.Count.EqualTo(5));
            Assert.That(header.Boundary.Coordinates[0][0][0], Is.EqualTo(106.12));
            Assert.That(header.Boundary.Coordinates[0][0][1], Is.EqualTo(10.34));
        });
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenOrchardBelongsToAnotherOwner_ReturnsNull()
    {
        var otherOwnerId = await SeedOwnerAsync();
        var otherOrchardId = await SeedOrchardAsync(otherOwnerId, CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var callerId = await SeedOwnerAsync();

        var callerHeader = await GetOrchardByOwnerIdAsync(callerId);
        var otherHeader = await GetOrchardByOwnerIdAsync(otherOwnerId);

        Assert.Multiple(() =>
        {
            Assert.That(callerHeader, Is.Null, "A caller without an orchard must not see another owner's orchard.");
            Assert.That(otherHeader?.OrchardId, Is.EqualTo(otherOrchardId));
        });
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenBoundaryNotConfigured_ReturnsNullBoundary()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, boundary: null);

        var header = await GetOrchardByOwnerIdAsync(ownerId);

        Assert.That(header, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(header!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(header.Boundary, Is.Null);
        });
    }
}
