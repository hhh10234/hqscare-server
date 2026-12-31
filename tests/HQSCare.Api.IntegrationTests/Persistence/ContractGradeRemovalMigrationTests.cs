using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

// The grade agreed in a contract before the field was removed stays readable in the quality criteria.
[TestFixture]
[NonParallelizable]
public class ContractGradeRemovalMigrationTests
{
    private const string PreviousMigration = "20261228183930_AddCommitmentAdjustmentCancellation";

    [Test]
    public async Task Upgrade_MovesTheAgreedGradeIntoTheQualityCriteria()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, PreviousMigration);
        var day = new DateOnly(2026, 12, 10);
        Guid fruit = Guid.NewGuid(), unit = Guid.NewGuid(), contract = Guid.NewGuid(), request = Guid.NewGuid();
        Guid graded = Guid.NewGuid(), named = Guid.NewGuid(), plain = Guid.NewGuid(), full = Guid.NewGuid(), supply = Guid.NewGuid();
        var longText = new string('x', 995);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO FruitTypes (Id, Code, Name) VALUES ({fruit}, 'CGR-F', N'Fruit');
            INSERT INTO Units (Id, Code, Name) VALUES ({unit}, 'CGR-U', N'Unit');
            INSERT INTO OutputContracts (Id, ContractCode, BuyerName, SigningDate, ExpiryDate, Status, CreatedAt)
                VALUES ({contract}, 'CGR-C', N'Buyer', {day}, {day.AddMonths(1)}, {(int)OutputContractStatus.Open}, SYSDATETIMEOFFSET());
            INSERT INTO ContractItems (Id, OutputContractId, FruitTypeId, UnitId, QualityCriteria, Grade, RequiredQuantity, QuantityDeliveredToBuyer, AgreedUnitPrice, DeliveryDeadline, CreatedAt)
                VALUES ({graded}, {contract}, {fruit}, {unit}, N'Vỏ xanh', N' Loại 1 ', 10, 0, 1000, {day}, SYSDATETIMEOFFSET()),
                       ({named}, {contract}, {fruit}, {unit}, N'Loại 1, vỏ xanh', N'Loại 1', 10, 0, 1000, {day}, SYSDATETIMEOFFSET()),
                       ({plain}, {contract}, {fruit}, {unit}, N'Vỏ vàng', NULL, 10, 0, 1000, {day}, SYSDATETIMEOFFSET()),
                       ({full}, {contract}, {fruit}, {unit}, {longText}, N'Loại 1', 10, 0, 1000, {day}, SYSDATETIMEOFFSET());
            INSERT INTO OrchardSupplyRequests (Id, OutputContractId, RequestCode, Status, CreatedAt) VALUES ({request}, {contract}, 'CGR-R', {(int)SupplyRequestStatus.Draft}, SYSDATETIMEOFFSET());
            INSERT INTO SupplyRequestItems (Id, OrchardSupplyRequestId, ContractItemId, QuantityNeeded, QualityCriteria, ResponseDeadline, DeliveryDeadline, CreatedAt)
                VALUES ({supply}, {request}, {graded}, 10, N'Trái 1,2 kg', {day}, {day}, SYSDATETIMEOFFSET());
            """, ct);

        await lease.MigrateAsync(ct);

        await using var after = new ApplicationDbContext(options);
        var criteria = await after.ContractItems.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.QualityCriteria, ct);
        var requested = await after.Set<SupplyRequestItem>().AsNoTracking().Select(i => i.QualityCriteria).SingleAsync(ct);
        Assert.Multiple(() =>
        {
            Assert.That(criteria[graded], Is.EqualTo("Vỏ xanh (Hạng: Loại 1)"));
            Assert.That(criteria[named], Is.EqualTo("Loại 1, vỏ xanh"), "Already named there.");
            Assert.That(criteria[plain], Is.EqualTo("Vỏ vàng"));
            Assert.That(criteria[full], Is.EqualTo(longText), "No room left in the column.");
            Assert.That(requested, Is.EqualTo("Trái 1,2 kg (Hạng: Loại 1)"));
        });
    }
}
