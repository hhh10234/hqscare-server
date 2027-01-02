using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class OrchardBoundaryOverlapIntegrationTests
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void SetUp() => _factory = new CustomWebApplicationFactory();

    [OneTimeTearDown]
    public void TearDown() => _factory.Dispose();

    private static Polygon Rectangle(double x1, double y1, double x2, double y2) =>
        Factory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    [TestCase(0.5, 0.2, 1.5, 0.8, true)]
    [TestCase(0.999999999, 0.2, 1.5, 0.8, true)]
    [TestCase(0.1, 0.1, 0.9, 0.9, true)]
    [TestCase(-0.1, -0.1, 1.1, 1.1, true)]
    [TestCase(0, 0, 1, 1, true)]
    [TestCase(1, 0, 2, 1, false)]
    [TestCase(1, 1, 2, 2, false)]
    [TestCase(1.1, 0, 2, 1, false)]
    public async Task SqlPredicate_HandlesInteriorsAndTouching(
        double x1, double y1, double x2, double y2, bool conflict)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var orchard = MemberOrchard.Create($"Overlap SQL {Guid.NewGuid():N}", "Test address");
        orchard.UpdateBoundary(Rectangle(-80, -40, -79, -39));
        orchard.Deactivate("Test inactive boundary remains reserved");
        db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"OV{Guid.NewGuid():N}"[..20];
#endif
        await db.SaveChangesAsync();
        var repository = scope.ServiceProvider.GetRequiredService<IMemberOrchardRepository>();

        var actual = await repository.HasConflictingBoundaryAsync(Guid.NewGuid(),
            Rectangle(-80 + x1, -40 + y1, -80 + x2, -40 + y2));
        var selfExcluded = await repository.HasConflictingBoundaryAsync(orchard.Id, orchard.Boundary!);

        Assert.Multiple(() =>
        {
            Assert.That(actual, Is.EqualTo(conflict));
            Assert.That(selfExcluded, Is.False);
        });
        await transaction.RollbackAsync();
    }

    [Test]
    public async Task ConfigureBoundary_TwoOwnersSubmitSameArea_OnlyOneCommits()
    {
        using var firstClient = _factory.CreateClient();
        using var secondClient = _factory.CreateClient();
        var firstId = await SeedOwnedOrchardAsync(firstClient);
        var secondId = await SeedOwnedOrchardAsync(secondClient);
        var firstBoundary = await firstClient.GetFromJsonAsync<BoundaryResponse>($"/api/orchards/{firstId}/boundary");
        var secondBoundary = await secondClient.GetFromJsonAsync<BoundaryResponse>($"/api/orchards/{secondId}/boundary");
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid id, string rowVersion)
        {
            await start.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return await client.PostAsJsonAsync($"/api/orchards/{id}/boundary", new
            {
                boundary = new
                {
                    type = "Polygon",
                    coordinates = (double[][][])
                    [
                        [[-60, -20], [-59.99, -20], [-59.99, -19.99], [-60, -19.99], [-60, -20]]
                    ]
                },
                rowVersion
            });
        }
        var firstRequest = SubmitAsync(firstClient, firstId, firstBoundary!.RowVersion);
        var secondRequest = SubmitAsync(secondClient, secondId, secondBoundary!.RowVersion);
        start.SetResult();
        var responses = await Task.WhenAll(firstRequest, secondRequest);
        try
        {
            Assert.That(responses.Select(response => response.StatusCode),
                Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
            var rejected = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo("MemberOrchard.BoundaryOverlapsAnotherOrchard"));
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = new[] { firstId, secondId };
            var savedCount = await db.MemberOrchards.CountAsync(orchard => ids.Contains(orchard.Id) && orchard.Boundary != null);
            var historyCount = await db.ChangeHistories.CountAsync(history => ids.Contains(history.EntityId) && history.EntityType == "MemberOrchard");
            Assert.Multiple(() =>
            {
                Assert.That(savedCount, Is.EqualTo(1));
                Assert.That(historyCount, Is.EqualTo(1));
            });
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    public async Task RelocateBoundary_OverlapsAnotherOwner_Returns409WithoutSnapshotOrMutation()
    {
        using var client = _factory.CreateClient();
        using var otherClient = _factory.CreateClient();
        var orchardId = await SeedOwnedOrchardAsync(client);
        var otherId = await SeedOwnedOrchardAsync(otherClient);
        var original = Rectangle(-40, -10, -39.99, -9.99);
        await using (var seed = _factory.Services.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = await db.MemberOrchards.SingleAsync(item => item.Id == orchardId);
            var other = await db.MemberOrchards.SingleAsync(item => item.Id == otherId);
            orchard.UpdateBoundary(original);
            other.UpdateBoundary(Rectangle(-39.1, -10.1, -38.9, -9.9));
            await db.SaveChangesAsync();
        }
        var before = await client.GetFromJsonAsync<BoundaryResponse>($"/api/orchards/{orchardId}/boundary");
        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/relocate", new
        {
            targetCenter = new { longitude = -39.0, latitude = -10.0 },
            boundaryRowVersion = before!.RowVersion
        });
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await verifyDb.MemberOrchards.AsNoTracking().SingleAsync(item => item.Id == orchardId);
        var snapshotCount = await verifyDb.OrchardLayoutVersions.CountAsync(version => version.MemberOrchardId == orchardId);
        var historyCount = await verifyDb.ChangeHistories.CountAsync(history => history.EntityId == orchardId);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.BoundaryOverlapsAnotherOrchard"));
            Assert.That(saved.Boundary!.EqualsExact(original), Is.True);
            Assert.That(Convert.ToBase64String(saved.RowVersion), Is.EqualTo(before.RowVersion));
            Assert.That(snapshotCount, Is.Zero);
            Assert.That(historyCount, Is.Zero);
        });
    }

    private async Task<Guid> SeedOwnedOrchardAsync(HttpClient client)
    {
        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = MemberOrchard.Create($"Concurrent boundary {Guid.NewGuid():N}", "Test address", ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"RC{Guid.NewGuid():N}"[..20];
#endif
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    [Test]
    public async Task GlobalBoundaryLock_DifferentOrchards_CannotValidateUntilFirstCommit()
    {
        await using var first = _factory.Services.CreateAsyncScope();
        await using var second = _factory.Services.CreateAsyncScope();
        var firstDb = first.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var candidate = Rectangle(-70, -30, -69, -29);
        var firstOrchard = MemberOrchard.Create($"First boundary {Guid.NewGuid():N}", "Test address");
        var secondOrchard = MemberOrchard.Create($"Second boundary {Guid.NewGuid():N}", "Test address");

        await using var firstTx = await first.ServiceProvider.GetRequiredService<ISpatialTransactionManager>()
            .BeginSpatialTransactionAsync(firstOrchard.Id);
        Assert.That(firstTx.IsAcquired, Is.True);
        Assert.That(await first.ServiceProvider.GetRequiredService<IOrchardBoundaryLock>().AcquireAsync(), Is.True);
        await using var secondTx = await second.ServiceProvider.GetRequiredService<ISpatialTransactionManager>()
            .BeginSpatialTransactionAsync(secondOrchard.Id);
        Assert.That(secondTx.IsAcquired, Is.True, "Different orchard spatial locks must not collide.");

        // First remains uncommitted for the entire contender acquisition: the real SQL lock must time out.
        var acquired = await second.ServiceProvider.GetRequiredService<IOrchardBoundaryLock>().AcquireAsync();
        Assert.That(acquired, Is.False, "The contender must not enter its overlap query while the first writer owns the lock.");
        await secondTx.RollbackAsync();

        firstOrchard.UpdateBoundary(candidate);
        firstDb.MemberOrchards.Add(firstOrchard);
#if !NAME_KEY_DROP
        firstDb.Entry(firstOrchard).Property<string>("OrchardCode").CurrentValue = $"LK{Guid.NewGuid():N}"[..20];
#endif
        await firstDb.SaveChangesAsync();
        await firstTx.CommitAsync();

        await using var after = _factory.Services.CreateAsyncScope();
        await using var afterTx = await after.ServiceProvider.GetRequiredService<ISpatialTransactionManager>()
            .BeginSpatialTransactionAsync(secondOrchard.Id);
        Assert.That(await after.ServiceProvider.GetRequiredService<IOrchardBoundaryLock>().AcquireAsync(), Is.True);
        Assert.That(await after.ServiceProvider.GetRequiredService<IMemberOrchardRepository>()
            .HasConflictingBoundaryAsync(secondOrchard.Id, candidate), Is.True);
        await afterTx.RollbackAsync();
    }
}
