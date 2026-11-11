using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ResetOrchardOwnerAccessCommitTests
{
    [Test]
    public async Task Handle_WhenCommitConflicts_DoesNotReleaseTemporaryCredentialOrSuccessLog()
    {
        var logs = new SecurityLogCollector();
        var logged = false;
        var behaviour = new UnitOfWorkBehaviour<ResetOrchardOwnerAccessCommand, Result<ResetOrchardOwnerAccessResponseDto>>(
            new ConflictUnitOfWork(), new TypedResultFailureFactory<ResetOrchardOwnerAccessResponseDto>(), logs);

        var response = await behaviour.Handle(
            new ResetOrchardOwnerAccessCommand(Guid.NewGuid(), true, "Identity checked", [1]),
            () =>
            {
                logs.Enqueue(() => logged = true);
                return Task.FromResult(Result.Success(new ResetOrchardOwnerAccessResponseDto("test-only-placeholder")));
            }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(response.IsFailure, Is.True);
            Assert.That(response.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(() => response.Value, Throws.InvalidOperationException);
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
