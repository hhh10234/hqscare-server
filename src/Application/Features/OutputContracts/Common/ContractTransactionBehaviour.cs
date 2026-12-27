using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class ContractTransactionBehaviour<TRequest, TResponse>(
    IContractTransactionManager transactionManager,
    IResultFailureFactory<TResponse> failureFactory,
    ISecurityLogCollector securityLogCollector,
    ISupplyRequestMutationStore? supplyRequests = null,
    ICommitmentMutationContext? commitments = null,
    ICurrentUser? actor = null,
    IDeliveryMutationContext? deliveries = null,
    IInspectionMutationContext? inspections = null,
    IOfferResponseContext? offers = null)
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
                    return failureFactory.Create(OrchardSupplyRequestErrors.NotFound(child.SupplyRequestId));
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
                        return failureFactory.Create(OutputCommitmentErrors.NotFound(existing.CommitmentId));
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
                    return failureFactory.Create(DeliveryLotErrors.NotFound(existingLot.DeliveryLotId));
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
                        OfferTarget.SettlementStatement => HQSCare.Domain.Errors.SettlementStatementErrors.NotFound(offer.TargetId),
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
