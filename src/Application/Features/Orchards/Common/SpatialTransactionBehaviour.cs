using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class SpatialTransactionBehaviour<TRequest, TResponse>(
    ISpatialTransactionManager transactionManager,
    IResultFailureFactory<TResponse> failureFactory,
    IOrchardBoundaryLock boundaryLock)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        if (request is not ISpatialCommand spatialCommand)
        {
            return await next();
        }

        await using var scope = await transactionManager.BeginSpatialTransactionAsync(spatialCommand.OrchardId, ct);
        if (!scope.IsAcquired)
        {
            return failureFactory.Create(CommonErrors.ConcurrencyConflict);
        }

        try
        {
            if (request is IOrchardBoundaryCommand && !await boundaryLock.AcquireAsync(ct))
            {
                await scope.RollbackAsync(CancellationToken.None);
                return failureFactory.Create(CommonErrors.ConcurrencyConflict);
            }

            var response = await next();

            if (response.IsFailure)
            {
                await scope.RollbackAsync(CancellationToken.None);
                return response;
            }

            await scope.CommitAsync(ct);
            return response;
        }
        catch
        {
            await scope.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
