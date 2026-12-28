using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;

internal sealed class PreviewProtocolQueryHandler(
    ScopedProtocolPublication publication, IPublicationTransactionManager transactions)
    : IRequestHandler<PreviewProtocolQuery, Result<ProtocolImpactResponse>>
{
    public async Task<Result<ProtocolImpactResponse>> Handle(PreviewProtocolQuery request, CancellationToken cancellationToken)
    {
        var proposal = request.CreateCommand is { } create
            ? ProtocolPublicationProposal.From(create)
            : ProtocolPublicationProposal.From(request.UpdateCommand!);
        if (!publication.Enabled)
        {
            return await publication.PreviewAsync(proposal, cancellationToken);
        }

        await using var transaction = await transactions.BeginProtocolProductsScopeAsync([], cancellationToken);
        await transactions.LockProtocolVarietyAsync(proposal.VarietyId, proposal.TargetId, cancellationToken);
        var result = await publication.PreviewAsync(proposal, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
