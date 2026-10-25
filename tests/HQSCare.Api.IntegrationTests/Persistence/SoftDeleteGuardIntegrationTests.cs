using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class SoftDeleteGuardIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChangesAsync_WhenSoftDeletableEntityRemovedDirectly_ShouldThrowInvalidOperationException()
    {
        // Arrange: Create a user with at least one refresh token
        var email = $"soft_delete_guard_{Guid.NewGuid():N}@test.com";
        Guid userId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var setupUow = setupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var timeProvider = setupScope.ServiceProvider.GetRequiredService<TimeProvider>();

            var username = $"user_{Guid.NewGuid():N}"[..15];
            var user = User.Create(username, email, "PasswordHash123!", "Soft Delete Guard User");
            var refreshToken = RefreshToken.Create(
                user.Id,
                $"token_{Guid.NewGuid():N}",
                timeProvider.GetUtcNow().AddDays(7),
                timeProvider.GetUtcNow(),
                Guid.NewGuid());
            user.AddRefreshToken(refreshToken);

            setupContext.Users.Add(user);
            var initialSave = await setupUow.SaveChangesAsync(CancellationToken.None);
            Assert.That(initialSave.IsSuccess, Is.True);
            userId = user.Id;
        }

        // Act & Assert: in a tracked scope, call Remove on User, then call SaveChangesAsync
        using (var actScope = _factory.Services.CreateScope())
        {
            var actContext = actScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var actUow = actScope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var trackedUser = await actContext.Users
                .Include(u => u.RefreshTokens)
                .FirstAsync(u => u.Id == userId);

            actContext.Users.Remove(trackedUser);

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await actUow.SaveChangesAsync(CancellationToken.None);
            });
        }

        // Verify in a new scope with IgnoreQueryFilters: user still has IsDeleted = false and refresh token still exists
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userAfter = await verifyContext.Users
                .IgnoreQueryFilters()
                .Include(u => u.RefreshTokens)
                .FirstOrDefaultAsync(u => u.Id == userId);

            Assert.That(userAfter, Is.Not.Null);
            Assert.That(userAfter!.IsDeleted, Is.False);
            Assert.That(userAfter.RefreshTokens, Is.Not.Empty);
        }
    }
}
