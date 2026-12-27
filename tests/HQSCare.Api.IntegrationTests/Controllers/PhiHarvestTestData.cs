using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class PhiHarvestTestData
{
    // AMENDMENT-v0.6 §4: lots are checked against harvests in kg, so contract items of lot tests use the shared KG unit.
    public static async Task<Unit> KgUnitAsync(ApplicationDbContext db)
    {
        var unit = db.Units.Local.SingleOrDefault(u => u.Code == "KG") ?? await db.Units.SingleOrDefaultAsync(u => u.Code == "KG");
        if (unit is null)
        {
            unit = Unit.Create("KG", "Kilogram");
            db.Units.Add(unit);
        }

        return unit;
    }

    // A harvest record without PHI evidence, for paths that stop before the PHI check.
    public static async Task<Guid> SeedHarvestAsync(CustomWebApplicationFactory factory, Guid seasonId, DateOnly harvestDate,
        decimal quantityKg = 100m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == seasonId);
        var unit = await KgUnitAsync(db);
        var harvest = HarvestRecord.Create(season.Id, season.ZoneId, unit.Id, unit.Code, harvestDate, quantityKg, season);
        Assert.That(harvest.IsSuccess, Is.True, harvest.Error?.Description);
        db.HarvestRecords.Add(harvest.Value);
        await db.SaveChangesAsync();
        return harvest.Value.Id;
    }

    public static async Task<Guid> SeedDeliverableHarvestAsync(CustomWebApplicationFactory factory, Guid seasonId,
        Guid ownerId, Guid verifierId, DateOnly harvestDate, decimal quantityKg = 100m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == seasonId);
        var unit = await KgUnitAsync(db);

        await SeedCoverageAsync(db, season, ownerId, verifierId, harvestDate, nonUse: true);
        var harvest = HarvestRecord.Create(season.Id, season.ZoneId, unit.Id, unit.Code, harvestDate, quantityKg, season);
        Assert.That(harvest.IsSuccess, Is.True, harvest.Error?.Description);
        db.HarvestRecords.Add(harvest.Value);
        await db.SaveChangesAsync();
        Assert.That(await db.HarvestRecords.AsNoTracking().AnyAsync(h => h.Id == harvest.Value.Id && h.HarvestDate == harvestDate), Is.True);
        return harvest.Value.Id;
    }

    public static Task<Guid> SeedCoverageAsync(ApplicationDbContext db, CropSeason season,
        Guid ownerId, Guid verifierId, DateOnly through, bool nonUse = false) =>
        SeedEvidenceAsync(db, season, nonUse ? PhiEvidenceKind.NonUse : PhiEvidenceKind.Coverage,
            ownerId, verifierId, FieldContent(season.StartDate) with { EndDate = through });

    public static async Task<Guid> SeedApplicationAsync(ApplicationDbContext db, CropSeason season,
        Guid ownerId, Guid verifierId, DateOnly applied, int? interval, Guid? productId = null, Guid? taskResourceId = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        if (!productId.HasValue)
        {
            var product = InputProduct.Create($"Test pesticide {suffix}", "Pesticide", "Bottle", registrationCode: $"REG-{suffix}",
                preHarvestIntervalDays: 14);
            db.InputProducts.Add(product);
            productId = product.Id;
        }

        Guid? labelRevisionId = null;
        if (interval.HasValue)
        {
            var registrationCode = await db.InputProducts.AsNoTracking().Where(p => p.Id == productId)
                .Select(p => p.RegistrationCode).SingleOrDefaultAsync() ?? $"REG-{suffix}";
            var label = FieldContent(season.StartDate) with
            {
                RegistrationCode = registrationCode,
                RegistrationVersion = "HISTORICAL-1",
                ApplicationUse = "Pest control",
                ApplicationMethod = "Spray",
                MinimumDose = 1m,
                MaximumDose = 3m,
                DoseUnit = "L/ha",
                PreHarvestIntervalDays = interval,
                ReEntryIntervalHours = 24
            };
            labelRevisionId = await SeedEvidenceAsync(db, season, PhiEvidenceKind.LabelBasis, ownerId, verifierId, label, productId);
        }

        return await SeedEvidenceAsync(db, season, PhiEvidenceKind.Application, ownerId, verifierId,
            FieldContent(applied) with
            {
                LabelEvidenceRevisionId = labelRevisionId,
                ApplicationUse = "Pest control",
                ApplicationMethod = "Spray",
                Dose = 2m,
                DoseUnit = "L/ha"
            }, productId, taskResourceId);
    }

    private static async Task<Guid> SeedEvidenceAsync(ApplicationDbContext db, CropSeason season, PhiEvidenceKind kind,
        Guid ownerId, Guid verifierId, PhiEvidenceContent content, Guid? productId = null, Guid? taskResourceId = null)
    {
        var document = PhiEvidenceDocument.Create(season.Id, season.ZoneId, season.VarietyId, kind, null, productId, taskResourceId);
        var now = TimeProvider.System.GetUtcNow();
        var revision = document.Submit(content, ownerId, now);
        var review = document.Review(revision, true, "Checked signed source", verifierId, now);
        Assert.That(review.IsSuccess, Is.True, review.Error?.Description);
        await db.AddRangeAsync(document, revision);
        await db.SaveChangesAsync();
        var verified = await db.PhiEvidenceRevisions.AsNoTracking().SingleAsync(r => r.Id == revision.Id);
        Assert.Multiple(() =>
        {
            Assert.That(verified.Date, Is.EqualTo(content.Date));
            Assert.That(verified.Status, Is.EqualTo(PhiEvidenceStatus.Verified));
            Assert.That(verified.ReviewedBy, Is.EqualTo(verifierId));
        });
        return revision.Id;
    }

    private static PhiEvidenceContent FieldContent(DateOnly date) => new(
        date, null, "Signed field register", "Auditable field register excerpt", "Historical field event",
        null, null, null, null, null, null, null, null, null, null, null);
}
