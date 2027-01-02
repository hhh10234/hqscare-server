using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;

internal sealed class GetOrchardMapQueryHandler(
    IOrchardMapQueries orchardMapQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetOrchardMapQuery, Result<OrchardMapResponse>>
{
    private static readonly OrchardMapLayer[] _allLayers =
        [OrchardMapLayer.Boundary, OrchardMapLayer.Zones, OrchardMapLayer.Rows, OrchardMapLayer.Positions];

    public async Task<Result<OrchardMapResponse>> Handle(GetOrchardMapQuery request, CancellationToken cancellationToken)
    {
        var headers = await orchardMapQueries.GetOwnedHeadersAsync(
            currentUser.Id, request.OrchardId, cancellationToken);
        if (headers.Count > 1)
        {
            return Result.Failure<OrchardMapResponse>(MemberOrchardErrors.SelectionRequired);
        }

        var header = headers.SingleOrDefault();
        if (header is null)
        {
            return Result.Failure<OrchardMapResponse>(MemberOrchardErrors.NotFoundForOwner);
        }

        // Without a boundary no Zone can exist yet, so the map reports "no spatial data" instead of querying the layers.
        if (header.Boundary is null)
        {
            return Result.Success(new OrchardMapResponse(
                header.OrchardId,
                header.OrchardName,
                header.Status,
                HasBoundary: false,
                Boundary: null,
                Zones: [],
                Rows: [],
                Positions: [],
                TruncatedLayers: []));
        }

        IReadOnlyCollection<OrchardMapLayer> layers = request.Layers is { Count: > 0 }
            ? request.Layers.Distinct().ToArray()
            : _allLayers;

        // The validator guarantees that the four bounds are either all present or all absent.
        var area = request.MinLongitude is { } minLongitude
            && request.MinLatitude is { } minLatitude
            && request.MaxLongitude is { } maxLongitude
            && request.MaxLatitude is { } maxLatitude
            ? new MapBoundingBox(minLongitude, minLatitude, maxLongitude, maxLatitude)
            : null;

        var mapLayers = await orchardMapQueries.GetMapLayersAsync(
            header.OrchardId,
            layers,
            area,
            timeProvider.GetVietnamToday(),
            cancellationToken);

        return Result.Success(new OrchardMapResponse(
            header.OrchardId,
            header.OrchardName,
            header.Status,
            HasBoundary: true,
            Boundary: layers.Contains(OrchardMapLayer.Boundary) ? header.Boundary : null,
            mapLayers.Zones,
            mapLayers.Rows,
            mapLayers.Positions,
            mapLayers.TruncatedLayers));
    }
}
