using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Api.IntegrationTests.Controllers;

// Historical assignments predate the single-worker invitation rule.
internal sealed record LegacyWorkerAssignment(Guid TaskId, Guid WorkerId, DateTimeOffset JoinedAt)
{
    internal Task InsertAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO [CareTaskWorkers] ([Id], [CareTaskId], [WorkerId], [JoinedAt]) VALUES ({Guid.NewGuid()}, {TaskId}, {WorkerId}, {JoinedAt})",
            ct);
}
