using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class ContractTransactionBehaviour<TRequest, TResponse>(
    IContractTransactionManager transactionManager,
    IResultFailureFactory<TResponse> failureFactory,
    ISecurityLogCollector securityLogCollector,
    HQSCare.Application.Features.SupplyRequests.ISupplyRequestMutationStore? supplyRequests = null,
    HQSCare.Application.Features.Commitments.ICommitmentMutationContext? commitments = null,
    ICurrentUser? actor = null,
    HQSCare.Application.Features.DeliveryLots.IDeliveryMutationContext? deliveries = null,
    HQSCare.Application.Features.DeliveryLots.IInspectionMutationContext? inspections = null,
    HQSCare.Application.Features.OfferResponses.IOfferResponseContext? offers = null)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IContractMutationCommand command)
        {
            return await next();
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var contractId = command.OutputContractId;
            if (command is ISupplyRequestMutationCommand child)
            {
                var candidate = await supplyRequests!.ResolveContractIdAsync(child.SupplyRequestId, cancellationToken);
                if (candidate is null)
                {
                    return failureFactory.Create(HQSCare.Domain.Errors.OrchardSupplyRequestErrors.NotFound(child.SupplyRequestId));
                }
                contractId = candidate.Value;
            }
            if (command is ICommitmentMutationCommand commitment)
            {
                var itemIds = commitment.SupplyRequestItemIds;
                if (commitment is IExistingCommitmentMutationCommand existing)
                {
                    var itemId = await commitments!.ResolveSupplyItemAsync(existing.OrchardId, existing.CommitmentId, actor!.Id, cancellationToken);
                    if (itemId is null)
                    {
                        return failureFactory.Create(HQSCare.Domain.Errors.OutputCommitmentErrors.NotFound(existing.CommitmentId));
                    }
                    itemIds = [itemId.Value];
                }
                var resolved = await commitments!.ResolveContractAsync(commitment.OrchardId, itemIds, actor!.Id, cancellationToken);
                if (resolved.IsFailure)
                {
                    return failureFactory.Create(resolved.Error);
                }
                contractId = resolved.Value;
            }
            if (command is IDeliveryMutationCommand delivery)
            {
                var resolved = await deliveries!.ResolveContractAsync(delivery.OrchardId, delivery.SupplyRequestItemId, actor!.Id, cancellationToken);
                if (resolved.IsFailure)
                {
                    return failureFactory.Create(resolved.Error);
                }
                contractId = resolved.Value;
            }
            if (command is IDeliveryLotMutationCommand existingLot)
            {
                var candidate = await inspections!.ResolveContractAsync(existingLot.DeliveryLotId, cancellationToken);
                if (candidate is null)
                {
                    return failureFactory.Create(HQSCare.Domain.Errors.DeliveryLotErrors.NotFound(existingLot.DeliveryLotId));
                }
                contractId = candidate.Value;
            }
            if (command is IOfferMutationCommand offer)
            {
                var candidate = await offers!.ResolveContractAsync(offer.Target, offer.TargetId, cancellationToken);
                if (candidate is null)
                {
                    return failureFactory.Create(offer.Target switch
                    {
                        OfferTarget.Allocation => HQSCare.Domain.Errors.ContractAllocationErrors.NotFound(offer.TargetId),
                        OfferTarget.Supplementary => HQSCare.Domain.Errors.SupplementaryRequestErrors.NotFound(offer.TargetId),
                        _ => HQSCare.Domain.Errors.CommitmentAdjustmentErrors.NotFound(offer.TargetId)
                    });
                }
                contractId = candidate.Value;
            }
            var acquisition = await transactionManager.BeginAsync(contractId, cancellationToken);
            if (acquisition.IsFailure)
            {
                return failureFactory.Create(acquisition.Error);
            }

            await using var scope = acquisition.Value;
            if (command is IDeliveryMutationCommand)
            {
                deliveries!.PinLockedContract(contractId);
            }
            if (command is ICommitmentMutationCommand)
            {
                commitments!.PinLockedContract(contractId);
            }
            try
            {
                var response = await next();
                if (response.IsFailure)
                {
                    await scope.RollbackAsync(CancellationToken.None);
                    return response;
                }

                await scope.CommitAsync(cancellationToken);
                securityLogCollector.Execute();
                return response;
            }
            catch
            {
                // Commit can succeed even when a subscriber subsequently fails.
                if (!scope.IsCommitted)
                {
                    await scope.RollbackAsync(CancellationToken.None);
                }
                throw;
            }
        }
        finally
        {
            securityLogCollector.Clear();
        }
    }
}
