using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.InputCoordination.Common;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class InputCoordinationTransactionBehaviour<TRequest, TResponse>(
    IInputCoordinationTransactionManager transactions, IResultFailureFactory<TResponse> failures,
    InputCoordinationOperationContext operation, ICampaignPublicationEmails emails)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (request is not IInputCoordinationCommand command)
        {
            return await next();
        }

        var started = await transactions.BeginAsync(command.CampaignId, command.HandoverId, ct);
        if (started.IsFailure)
        {
            return failures.Create(started.Error);
        }

        await using var scope = started.Value;
        var isCommitted = false;
        TResponse response;
        try
        {
            response = await next();
            if (response.IsFailure)
            {
                await scope.RollbackAsync(CancellationToken.None);
                return response;
            }

            var committed = await scope.CommitAsync(ct);
            if (committed.IsFailure)
            {
                return failures.Create(committed.Error);
            }

            isCommitted = true;
        }
        catch
        {
            if (!isCommitted)
            {
                await scope.RollbackAsync(CancellationToken.None);
            }

            throw;
        }

        if (operation.TakePublication() is { } publishedId)
        {
            emails.TryQueue(publishedId);
        }

        return response;
    }
}
