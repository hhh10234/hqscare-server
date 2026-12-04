#if NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure.Services;

public static class NameKeyDropStartup
{
    public static async Task VerifyAsync(IServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await NameKeyReleaseSchema.VerifyDroppedAsync(db, ct);
    }
}
#endif
