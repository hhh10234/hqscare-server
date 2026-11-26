using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SupplyRequestSqlFailureObserver : DbCommandInterceptor
{
    public override async Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("Fe02Notification", StringComparison.Ordinal))
        {
            await TestContext.Out.WriteLineAsync($"Snapshot command failure: {eventData.Exception.GetType().Name}: {eventData.Exception.Message}");
        }
    }
}
