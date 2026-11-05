using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class PublicationTransactionBehaviour<TRequest, TResponse>(
    IPublicationTransactionManager transactionManager)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IPublicationCommand publicationCommand)
        {
            return await next();
        }

        await using var scope = await transactionManager.BeginPublicationScopeAsync(
            publicationCommand.CropSeasonId,
            cancellationToken);

        try
        {
            var response = await next();

            if (response.IsSuccess)
            {
                await scope.CommitAsync(cancellationToken);
            }
            else
            {
                await scope.RollbackAsync(CancellationToken.None);
            }

            return response;
        }
        catch
        {
            await scope.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
