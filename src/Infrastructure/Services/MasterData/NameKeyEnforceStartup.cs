using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure.Services;

public static class NameKeyEnforceStartup
{
    public static async Task VerifyAsync(IServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!await NameKeyReleaseSchema.IsEnforcedAsync(db, ct))
        {
            throw new InvalidOperationException("The Enforce API requires the applied NameKeyV1 release.");
        }
    }
}
