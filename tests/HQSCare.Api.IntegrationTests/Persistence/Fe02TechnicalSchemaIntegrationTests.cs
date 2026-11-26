using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Fe02TechnicalSchemaIntegrationTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly string[] _recipientKey = ["EventId", "RecipientId"];
    private CustomWebApplicationFactory _factory = null!;
    private List<Guid> _createdUserIds = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _createdUserIds = [];
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        try
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
            // Only this fixture's temporary rows: preserve other tests' and business records.
            await db.Fe02NotificationRecipients.Where(x => _createdUserIds.Contains(x.RecipientId)).ExecuteDeleteAsync();
            await db.Fe02NotificationJobs.Where(x => _createdUserIds.Contains(x.OriginalActorId)).ExecuteDeleteAsync();
            await db.StagedUploads.Where(x => _createdUserIds.Contains(x.UploadedBy)).ExecuteDeleteAsync();
        }
        finally
        {
            await _factory.DisposeAsync();
        }
    }

    [Test]
    public async Task Model_TechnicalSchema_MatchesApprovedBoundaries()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ledger = db.Model.FindEntityType(typeof(StagedUpload))!;
        var job = db.Model.FindEntityType(typeof(Fe02NotificationJob))!;
        var recipient = db.Model.FindEntityType(typeof(Fe02NotificationRecipient))!;
        Assert.Multiple(() =>
        {
            Assert.That(ledger.GetTableName(), Is.EqualTo("StagedUploads"));
            Assert.That(job.GetTableName(), Is.EqualTo("Fe02NotificationJobs"));
            Assert.That(recipient.GetTableName(), Is.EqualTo("Fe02NotificationRecipients"));
            Assert.That(ledger.GetDeclaredQueryFilters(), Is.Empty);
            Assert.That(job.GetDeclaredQueryFilters(), Is.Empty);
            Assert.That(recipient.GetDeclaredQueryFilters(), Is.Empty);
            Assert.That(ledger.FindProperty("RowVersion")!.IsConcurrencyToken, Is.True);
            Assert.That(ledger.FindProperty("RowVersion")!.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate));
            Assert.That(job.FindProperty("RowVersion")!.IsConcurrencyToken, Is.True);
            Assert.That(job.FindProperty("RowVersion")!.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate));
            Assert.That(recipient.FindPrimaryKey()!.Properties.Select(x => x.Name), Is.EqualTo(_recipientKey));
            Assert.That(ledger.GetForeignKeys().All(x => x.DeleteBehavior == DeleteBehavior.Restrict), Is.True);
            Assert.That(job.GetForeignKeys().All(x => x.DeleteBehavior == DeleteBehavior.Restrict), Is.True);
            Assert.That(recipient.GetForeignKeys().All(x => x.DeleteBehavior == DeleteBehavior.Restrict), Is.True);
            Assert.That(ledger.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "BlobObjectKey").IsUnique, Is.True);
            Assert.That(ledger.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "AttachmentId").GetFilter(), Is.EqualTo("[AttachmentId] IS NOT NULL"));
            Assert.That(recipient.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "NotificationId").GetFilter(), Is.EqualTo("[NotificationId] IS NOT NULL"));
        });
        var tableCount = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM sys.tables
            WHERE name IN ('StagedUploads','Fe02NotificationJobs','Fe02NotificationRecipients')
            """).SingleAsync();
        Assert.That(tableCount, Is.EqualTo(3));
        var rowVersionCount = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id
            WHERE t.name IN ('StagedUploads','Fe02NotificationJobs') AND c.name='RowVersion'
              AND TYPE_NAME(c.system_type_id)='timestamp' AND c.max_length=8 AND c.is_nullable=0
            """).SingleAsync();
        Assert.That(rowVersionCount, Is.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(ledger.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "AttachmentId").IsUnique, Is.True);
            Assert.That(recipient.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "NotificationId").IsUnique, Is.True);
        });
    }

    [Test]
    public async Task UploadLedger_PersistsAndRejectsDuplicateObjectKey()
    {
        var userId = await SeedUserAsync();
        var upload = NewUpload(userId);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.StagedUploads.Add(upload);
            await db.SaveChangesAsync();
        }
        using (var read = _factory.Services.CreateScope())
        {
            var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var actual = await db.StagedUploads.AsNoTracking().SingleAsync(x => x.Id == upload.Id);
            Assert.Multiple(() =>
            {
                Assert.That(actual.BlobObjectKey, Is.EqualTo(upload.BlobObjectKey));
                Assert.That(actual.UploadedBy, Is.EqualTo(userId));
                Assert.That(actual.Status, Is.EqualTo(StagedUploadStatus.Uploading));
                Assert.That(actual.Purpose, Is.EqualTo(ContractUploadPurpose.Commercial));
                Assert.That(actual.CreatedAt, Is.EqualTo(_now));
                Assert.That(actual.ExpiresAt, Is.EqualTo(_now.AddHours(24)));
                Assert.That(actual.FileSize, Is.EqualTo(100));
                Assert.That(actual.RowVersion, Has.Length.EqualTo(8));
                Assert.That(actual.AttachmentId, Is.Null);
            });
            var duplicate = NewUpload(userId);
            duplicate.BlobObjectKey = upload.BlobObjectKey;
            db.StagedUploads.Add(duplicate);
            Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Test]
    public async Task NotificationJob_PreservesSnapshotAndRejectsDuplicateRecipient()
    {
        var userId = await SeedUserAsync();
        var job = new Fe02NotificationJob
        {
            EventId = Guid.NewGuid(),
            EventKind = Fe02NotificationEventKind.SupplyRequestPublished,
            OriginalActorId = userId,
            TargetId = Guid.NewGuid(),
            OccurredAt = _now
        };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Fe02NotificationJobs.Add(job);
            db.Fe02NotificationRecipients.Add(new Fe02NotificationRecipient { EventId = job.EventId, RecipientId = userId });
            await db.SaveChangesAsync();
        }
        using var read = _factory.Services.CreateScope();
        var readDb = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actual = await readDb.Fe02NotificationJobs.AsNoTracking().SingleAsync(x => x.EventId == job.EventId);
        var recipient = await readDb.Fe02NotificationRecipients.AsNoTracking().SingleAsync(x => x.EventId == job.EventId);
        Assert.Multiple(() =>
        {
            Assert.That(actual.EventKind, Is.EqualTo(job.EventKind));
            Assert.That(actual.OriginalActorId, Is.EqualTo(userId));
            Assert.That(actual.TargetId, Is.EqualTo(job.TargetId));
            Assert.That(actual.OccurredAt, Is.EqualTo(_now));
            Assert.That(actual.Status, Is.EqualTo(Fe02NotificationJobStatus.Pending));
            Assert.That(actual.LeaseGeneration, Is.Zero);
            Assert.That(actual.LeaseOwner, Is.Null);
            Assert.That(actual.LeaseExpiresAt, Is.Null);
            Assert.That(actual.RowVersion, Has.Length.EqualTo(8));
            Assert.That(recipient.Status, Is.EqualTo(Fe02NotificationRecipientStatus.Pending));
            Assert.That(recipient.NotificationId, Is.Null);
        });
        Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => readDb.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({job.EventId},{userId},{"Pending"})
            """));
    }

    [TestCase("claim")]
    [TestCase("expiry")]
    public async Task Ledger_InvalidClaimAndExpiry_AreRejected(string invalidField)
    {
        var userId = await SeedUserAsync();
        var upload = NewUpload(userId);
        if (invalidField == "claim")
        {
            upload.Status = StagedUploadStatus.Claimed;
        }
        else
        {
            upload.ExpiresAt = upload.CreatedAt;
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.StagedUploads.Add(upload);
            Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        using var read = _factory.Services.CreateScope();
        var persisted = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().StagedUploads.AsNoTracking().AnyAsync(x => x.Id == upload.Id);
        Assert.That(persisted, Is.False);
    }

    private async Task<Guid> SeedUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var user = User.Create($"u{suffix}"[..15], $"ledger_{suffix}@test.com", "TestHash", "Ledger Test User");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        _createdUserIds.Add(user.Id);
        return user.Id;
    }

    private static StagedUpload NewUpload(Guid userId) => new()
    {
        Id = Guid.NewGuid(),
        BlobObjectKey = $"attachments/test/{Guid.NewGuid():N}",
        OriginalFileName = "document.pdf",
        ContentType = "application/pdf",
        FileSize = 100,
        UploadedBy = userId,
        Purpose = ContractUploadPurpose.Commercial,
        Status = StagedUploadStatus.Uploading,
        CreatedAt = _now,
        ExpiresAt = _now.AddHours(24)
    };
}
