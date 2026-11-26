using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class UnitOfWorkBehaviour<TRequest, TResponse>(
    IUnitOfWork uow,
    IResultFailureFactory<TResponse> failureFactory,
    ISecurityLogCollector securityLogCollector)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var executed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var response = await next();

            if (response.IsFailure)
            {
                return response;
            }

            var saveResult = await uow.SaveChangesAsync(cancellationToken);

            if (saveResult.IsFailure)
            {
                return failureFactory.Create(saveResult.Error);
            }

            // Contract mutations have an outer transaction; its owner emits success logs after commit.
            if (request is not IContractMutationCommand)
            {
                securityLogCollector.Execute();
            }
            executed = true;

            return response;
        }
        finally
        {
            if (!executed)
            {
                securityLogCollector.Clear();
            }
        }
    }
}
