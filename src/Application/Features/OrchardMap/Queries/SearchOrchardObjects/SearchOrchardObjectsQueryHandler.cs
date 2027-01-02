using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;

internal sealed class SearchOrchardObjectsQueryHandler(
    IOrchardMapQueries orchardMapQueries,
    ICurrentUser currentUser)
    : IRequestHandler<SearchOrchardObjectsQuery, Result<MapSearchResultResponse>>
{
    private static readonly OrchardObjectType[] _allTypes =
        [OrchardObjectType.Zone, OrchardObjectType.Row, OrchardObjectType.Position, OrchardObjectType.Plant];

    public async Task<Result<MapSearchResultResponse>> Handle(SearchOrchardObjectsQuery request, CancellationToken cancellationToken)
    {
        var headers = await orchardMapQueries.GetOwnedHeadersAsync(
            currentUser.Id, request.OrchardId, cancellationToken);
        if (headers.Count > 1)
        {
            return Result.Failure<MapSearchResultResponse>(MemberOrchardErrors.SelectionRequired);
        }

        var header = headers.SingleOrDefault();
        if (header is null)
        {
            return Result.Failure<MapSearchResultResponse>(MemberOrchardErrors.NotFoundForOwner);
        }

        if (request.HasObsoleteFruitTypeQuery)
        {
            return Result.Failure<MapSearchResultResponse>(ValidationError.FromItems(
                [new ValidationErrorItem("fruitType", CommonValidationCodes.FruitTypeUnsupported,
                    "The fruit type code filter is no longer supported. Use fruitTypeId instead.")]));
        }

        // Without a boundary no Zone can exist yet; the flag lets the client say "configure the boundary" rather than "no match".
        if (header.Boundary is null)
        {
            return Result.Success(new MapSearchResultResponse(HasBoundary: false, [], [], [], [], []));
        }

        // Clients may send decomposed Unicode (NFD); stored names are precomposed, so the term is normalized before matching.
        var searchTerm = string.IsNullOrWhiteSpace(request.SearchTerm)
            ? null
            : request.SearchTerm.Trim().Normalize(NormalizationForm.FormC);

        IReadOnlyCollection<PlantLifecycleStatus> lifecycleStatuses = request.LifecycleStatuses is { Count: > 0 }
            ? request.LifecycleStatuses.Distinct().ToArray()
            : [];

        IReadOnlyCollection<OrchardObjectType> objectTypes = request.ObjectTypes is { Count: > 0 }
            ? request.ObjectTypes.Distinct().ToArray()
            : _allTypes;

        var criteria = new OrchardSearchCriteria(
            searchTerm,
            request.ZoneId,
            request.RowId,
            request.VarietyId,
            lifecycleStatuses,
            objectTypes,
            request.IsEmptyPosition,
            FruitTypeId: request.FruitTypeId);

        var items = await orchardMapQueries.SearchAsync(header.OrchardId, criteria, cancellationToken);

        return Result.Success(new MapSearchResultResponse(
            HasBoundary: true,
            items.Zones,
            items.Rows,
            items.Positions,
            items.Plants,
            items.TruncatedTypes));
    }
}
