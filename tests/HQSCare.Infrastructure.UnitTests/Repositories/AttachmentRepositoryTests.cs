using System.Data.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

/// <summary>
/// Unit test seam for <see cref="AttachmentRepository"/> using a concrete non-connecting tracking harness.
/// Verifies entity staging in Added state, fail-fast connection guard, and zero implicit commit per ADR-009, ADR-014.
/// Mapped to Report-5.1_Unit-Test cases UT-ATT-001 and UT-ATT-002.
/// </summary>
[TestFixture]
public sealed class AttachmentRepositoryTests
{
    private sealed class TestSaveChangesInterceptor : SaveChangesInterceptor
    {
        public int CallCount { get; private set; }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            CallCount++;
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FailFastDbConnectionInterceptor : DbConnectionInterceptor
    {
        public int OpenAttemptCount { get; private set; }

        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result)
        {
            OpenAttemptCount++;
            throw new InvalidOperationException("Test harness error: Unit test must not open physical database connection.");
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            OpenAttemptCount++;
            throw new InvalidOperationException("Test harness error: Unit test must not open physical database connection.");
        }
    }

    private sealed record Harness(
        ApplicationDbContext Context,
        TestSaveChangesInterceptor SaveChangesInterceptor,
        FailFastDbConnectionInterceptor ConnectionInterceptor,
        Microsoft.Data.SqlClient.SqlConnection Connection) : IDisposable
    {
        public void Dispose()
        {
            Context.Dispose();
            Connection.Dispose();
        }
    }

    private static Harness CreateHarness()
    {
        var saveChangesInterceptor = new TestSaveChangesInterceptor();
        var connectionInterceptor = new FailFastDbConnectionInterceptor();
        var connection = new Microsoft.Data.SqlClient.SqlConnection();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .AddInterceptors(saveChangesInterceptor, connectionInterceptor)
            .Options;

        var context = new ApplicationDbContext(options);
        return new Harness(context, saveChangesInterceptor, connectionInterceptor, connection);
    }

    [Test]
    public async Task AddAsync_ValidAttachment_StagesInAddedStateWithZeroImplicitCommitAndZeroConnection()
    {
        // Arrange (UT-ATT-001: Concrete non-connecting tracking harness without credentials or TLS overrides)
        using var harness = CreateHarness();
        var repository = new AttachmentRepository(harness.Context);

        var attachment = Attachment.Create(
            "CareTask",
            Guid.NewGuid(),
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            "care-tasks/photos/photo-01.jpg",
            "photo-01.jpg",
            "image/jpeg",
            2048,
            Guid.NewGuid(),
            ActorType.User,
            DateTimeOffset.UtcNow);

        // Act
        await repository.AddAsync(attachment);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(harness.Context.Entry(attachment).State, Is.EqualTo(EntityState.Added));
            Assert.That(harness.SaveChangesInterceptor.CallCount, Is.EqualTo(0), "Zero implicit commit per ADR-009, ADR-014.");
            Assert.That(harness.ConnectionInterceptor.OpenAttemptCount, Is.EqualTo(0), "No physical database connection opened.");
        });
    }

    [Test]
    public void AddAsync_NullAttachment_ThrowsArgumentNullException()
    {
        // Arrange (UT-ATT-002: Null boundary check with zero-save and zero-open guards)
        using var harness = CreateHarness();
        var repository = new AttachmentRepository(harness.Context);

        // Act & Assert
        Assert.ThrowsAsync<ArgumentNullException>(async () => await repository.AddAsync(null!));
        Assert.Multiple(() =>
        {
            Assert.That(harness.SaveChangesInterceptor.CallCount, Is.EqualTo(0), "Zero implicit commit on null argument.");
            Assert.That(harness.ConnectionInterceptor.OpenAttemptCount, Is.EqualTo(0), "Zero connection open attempt on null argument.");
        });
    }
}
