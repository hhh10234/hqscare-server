using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ResetOrchardOwnerAccessCommitTests
{
    [Test]
    public async Task Handle_WhenCommitConflicts_ReportsConflictInsteadOfSuccessAndDropsQueuedLogs()
    {
        // Since DELTA-UC007-009 §5 the response carries no credential; a failed commit must still never look like success
        // (the reset link is activated only after a successful commit).
        var logs = new SecurityLogCollector();
        var logged = false;
        var behaviour = new UnitOfWorkBehaviour<ResetOrchardOwnerAccessCommand, Result>(
            new ConflictUnitOfWork(), new ResultFailureFactory(), logs);

        var response = await behaviour.Handle(
            new ResetOrchardOwnerAccessCommand(Guid.NewGuid(), true, "Identity checked", [1]),
            () =>
            {
                logs.Enqueue(() => logged = true);
                return Task.FromResult(Result.Success());
            }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(response.IsFailure, Is.True);
            Assert.That(response.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(logged, Is.False);
        });
    }

    private sealed class ConflictUnitOfWork : IUnitOfWork
    {
        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Result.Failure(CommonErrors.ConcurrencyConflict));
        }
    }
}
