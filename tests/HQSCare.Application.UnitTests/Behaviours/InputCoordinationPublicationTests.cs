using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using NUnit.Framework;
using HQSCare.Application.Features.InputCoordination.Common;

namespace HQSCare.Application.UnitTests.Behaviours;

[TestFixture]
public class InputCoordinationPublicationTests
{
    private sealed record CampaignCommand(Guid Id) : IRequest<Result>, IInputCoordinationCommand
    {
        public Guid? CampaignId => Id;
        public Guid? HandoverId => null;
    }

    private sealed class Transaction : IInputCoordinationTransactionScope
    {
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }
        public bool FailCommit { get; init; }
        public Task<Result> CommitAsync(CancellationToken ct)
        {
            Committed = !FailCommit;
            return Task.FromResult(FailCommit ? Result.Failure(CommonErrors.ConcurrencyConflict) : Result.Success());
        }
        public Task RollbackAsync(CancellationToken ct)
        {
            RolledBack = true;
            return Task.CompletedTask;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Transactions(Transaction transaction) : IInputCoordinationTransactionManager
    {
        public Task<Result<IInputCoordinationTransactionScope>> BeginAsync(Guid? campaignId, Guid? handoverId, CancellationToken ct) =>
            Task.FromResult(Result.Success<IInputCoordinationTransactionScope>(transaction));
    }

    private sealed class EmailQueue(Transaction transaction, bool accepts) : ICampaignPublicationEmails
    {
        public List<Guid> Campaigns { get; } = [];
        public bool TryQueue(Guid campaignId)
        {
            Assert.That(transaction.Committed, Is.True, "Email must only be queued after the SQL transaction commits.");
            Campaigns.Add(campaignId);
            return accepts;
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Publish_Committed_QueuesAfterCommitWithoutChangingResult(bool queueAccepts)
    {
        var transaction = new Transaction();
        var queue = new EmailQueue(transaction, queueAccepts);
        var operation = new InputCoordinationOperationContext();
        var campaign = Guid.NewGuid();
        var behaviour = new InputCoordinationTransactionBehaviour<CampaignCommand, Result>(new Transactions(transaction), new ResultFailureFactory(), operation, queue);
        var result = await behaviour.Handle(new CampaignCommand(campaign), () =>
        {
            operation.Published(campaign);
            Assert.That(queue.Campaigns, Is.Empty);
            return Task.FromResult(Result.Success());
        }, CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queue.Campaigns, Is.EqualTo(new[] { campaign }));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Publish_HandlerOrCommitFails_DoesNotQueueEmail(bool failsDuringCommit)
    {
        var transaction = new Transaction { FailCommit = failsDuringCommit };
        var queue = new EmailQueue(transaction, true);
        var operation = new InputCoordinationOperationContext();
        var campaign = Guid.NewGuid();
        var behaviour = new InputCoordinationTransactionBehaviour<CampaignCommand, Result>(new Transactions(transaction), new ResultFailureFactory(), operation, queue);
        var result = await behaviour.Handle(new CampaignCommand(campaign), () =>
        {
            operation.Published(campaign);
            return Task.FromResult(failsDuringCommit ? Result.Success() : Result.Failure(CommonErrors.ConcurrencyConflict));
        }, CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(queue.Campaigns, Is.Empty);
            Assert.That(transaction.Committed, Is.False);
            if (!failsDuringCommit)
            {
                Assert.That(transaction.RolledBack, Is.True);
            }
        });
    }
}
