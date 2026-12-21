using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Common;

public interface IProductUnitTransaction
{
    bool IsConflict(Exception exception);
    Task AbortAsync(CancellationToken ct);
}

// A failed handler bypasses UnitOfWork.SaveChangesAsync. Release any locks taken during validation too.
internal sealed class ProductUnitTransactionBehaviour<TRequest, TResponse>(
    IProductUnitTransaction transaction, IResultFailureFactory<TResponse> failures)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        try
        {
            return await next();
        }
        catch (Exception ex) when (transaction.IsConflict(ex))
        {
            return failures.Create(CommonErrors.ConcurrencyConflict);
        }
        finally
        {
            await transaction.AbortAsync(CancellationToken.None);
        }
    }
}
