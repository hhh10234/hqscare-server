using HQSCare.Application.Common.Time;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

// FE-02 AMENDMENT-v0.8: older flows allocate during registration and deliver at once; these helpers close registration
// and accept pending allocations or supplementary requests the way the cooperative and the orchard now must.
internal static class Fe02OfferTestData
{
    public static async Task CloseRegistrationForItemAsync(IServiceProvider services, Guid supplyRequestItemId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var request = await db.OrchardSupplyRequests.SingleAsync(r => r.SupplyRequestItems.Any(i => i.Id == supplyRequestItemId));
        if (!request.RegistrationClosed)
        {
            Assert.That(request.CloseRegistration(Guid.NewGuid(), DateTimeOffset.UtcNow).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }
    }

    public static async Task AcceptPendingAllocationsAsync(IServiceProvider services, Guid orchardId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamTime.GetVietnamToday(TimeProvider.System);
        foreach (var allocation in await db.ContractAllocations.Where(a => a.MemberOrchardId == orchardId && a.ResponseStatus == OfferResponseStatus.Pending).ToListAsync())
        {
            Assert.That(allocation.Accept(today, DateTimeOffset.UtcNow).IsSuccess, Is.True);
        }
        await db.SaveChangesAsync();
    }

    public static async Task AcceptPendingSupplementaryAsync(IServiceProvider services, Guid orchardId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamTime.GetVietnamToday(TimeProvider.System);
        foreach (var request in await db.SupplementaryRequests.Where(s => s.MemberOrchardId == orchardId && s.ResponseStatus == OfferResponseStatus.Pending).ToListAsync())
        {
            Assert.That(request.Accept(today, DateTimeOffset.UtcNow).IsSuccess, Is.True);
        }
        await db.SaveChangesAsync();
    }
}
