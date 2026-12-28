using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetProtocolWriteMode;

internal sealed class GetProtocolWriteModeQueryHandler(ScopedProtocolPublication publication)
    : IRequestHandler<GetProtocolWriteModeQuery, Result<ProtocolWriteModeResponse>>
{
    public async Task<Result<ProtocolWriteModeResponse>> Handle(
        GetProtocolWriteModeQuery request, CancellationToken cancellationToken)
    {
        var locked = !publication.Enabled && await publication.HasFinalScopesAsync(request.VarietyId, cancellationToken);
        return Result.Success(new ProtocolWriteModeResponse(publication.Enabled, locked));
    }
}
