using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class PasswordResetUnitOfWorkPersistenceTests
{
    private ServiceProvider _serviceProvider = null!;
    private IServiceScope _scope = null!;
    private ApplicationDbContext _context = null!;
    private IUnitOfWork _uow = null!;

    [SetUp]
    public void SetUp()
    {
        var connectionString = CustomWebApplicationFactory.DefaultIntegrationConnectionString;
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString);

        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);

        _serviceProvider = services.BuildServiceProvider();
        _scope = _serviceProvider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        _uow = _scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        if (_context is not null)
        {
            await _context.DisposeAsync();
        }
        _scope?.Dispose();
        if (_serviceProvider is not null)
        {
            await _serviceProvider.DisposeAsync();
        }
    }

    [Test]
    public async Task SaveChangesAsync_WhenCoordinationAndJobAdded_CommitsBothInSingleTransaction()
    {
        var userId = Guid.NewGuid();
        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        var job = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);

        _context.PasswordResetCoordinations.Add(coordination);
        _context.PasswordResetDeliveries.Add(job);

        var result = await _uow.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);

        using var verifyScope = _serviceProvider.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedCoord = await verifyContext.PasswordResetCoordinations.FindAsync(userId);
        var savedJob = await verifyContext.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == job.Id);

        Assert.That(savedCoord, Is.Not.Null);
        Assert.That(savedCoord!.LatestCommittedGeneration, Is.EqualTo(1));
        Assert.That(savedJob, Is.Not.Null);
        Assert.That(savedJob!.Generation, Is.EqualTo(1));
        Assert.That(savedJob.Status, Is.EqualTo(PasswordResetDeliveryStatus.Pending));
    }

    [Test]
    public async Task SaveChangesAsync_WhenConcurrencyConflictOnCoordination_Returns409ConcurrencyConflict()
    {
        var userId = Guid.NewGuid();
        var initialCoord = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        _context.PasswordResetCoordinations.Add(initialCoord);
        var initialSave = await _uow.SaveChangesAsync(CancellationToken.None);
        Assert.That(initialSave.IsSuccess, Is.True);

        using var concurrentScope = _serviceProvider.CreateScope();
        var concurrentContext = concurrentScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var concurrentUow = concurrentScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var concurrentCoord = await concurrentContext.PasswordResetCoordinations.FindAsync(userId);
        Assert.That(concurrentCoord, Is.Not.Null);
        concurrentCoord!.IncrementGeneration();
        var concurrentSave = await concurrentUow.SaveChangesAsync(CancellationToken.None);
        Assert.That(concurrentSave.IsSuccess, Is.True);

        // Stale update + new job in the same save
        initialCoord.IncrementGeneration();
        var conflictingJob = PasswordResetDelivery.Create(userId, generation: 3, DateTimeOffset.UtcNow);
        _context.PasswordResetDeliveries.Add(conflictingJob);

        var conflictingResult = await _uow.SaveChangesAsync(CancellationToken.None);

        Assert.That(conflictingResult.IsFailure, Is.True);
        Assert.That(conflictingResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(conflictingResult.Error.Type, Is.EqualTo(ErrorType.Conflict));

        // Verify with fresh scope/context that state was not partially committed
        using var verifyScope = _serviceProvider.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currentCoord = await verifyContext.PasswordResetCoordinations.FindAsync(userId);
        Assert.That(currentCoord, Is.Not.Null);
        Assert.That(currentCoord!.LatestCommittedGeneration, Is.EqualTo(2));

        var savedJob = await verifyContext.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == conflictingJob.Id);
        Assert.That(savedJob, Is.Null);
    }

    [Test]
    public async Task SaveChangesAsync_WhenDuplicateJobGeneration_Returns409UniqueConstraintViolation()
    {
        var userId = Guid.NewGuid();
        var initialCoord = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        var job1 = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        _context.PasswordResetCoordinations.Add(initialCoord);
        _context.PasswordResetDeliveries.Add(job1);
        var save1 = await _uow.SaveChangesAsync(CancellationToken.None);
        Assert.That(save1.IsSuccess, Is.True);

        // In a new scope: attempt to increment generation AND insert duplicate job (same UserId and Generation = 1)
        using var newScope = _serviceProvider.CreateScope();
        var newContext = newScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var newUow = newScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var coordToUpdate = await newContext.PasswordResetCoordinations.FindAsync(userId);
        Assert.That(coordToUpdate, Is.Not.Null);
        coordToUpdate!.IncrementGeneration();

        var duplicateJob = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        newContext.PasswordResetDeliveries.Add(duplicateJob);

        var duplicateResult = await newUow.SaveChangesAsync(CancellationToken.None);

        Assert.That(duplicateResult.IsFailure, Is.True);
        Assert.That(duplicateResult.Error, Is.EqualTo(CommonErrors.UniqueConstraintViolation));
        Assert.That(duplicateResult.Error.Type, Is.EqualTo(ErrorType.Conflict));

        // Verify with fresh scope/context that state was not partially committed
        using var verifyScope = _serviceProvider.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currentCoord = await verifyContext.PasswordResetCoordinations.FindAsync(userId);
        Assert.That(currentCoord, Is.Not.Null);
        Assert.That(currentCoord!.LatestCommittedGeneration, Is.EqualTo(1));

        var savedDuplicateJob = await verifyContext.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == duplicateJob.Id);
        Assert.That(savedDuplicateJob, Is.Null);

        var totalJobs = await verifyContext.PasswordResetDeliveries.CountAsync(d => d.UserId == userId);
        Assert.That(totalJobs, Is.EqualTo(1));
    }
}
