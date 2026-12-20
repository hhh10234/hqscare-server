using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetGradeSuggestions;

// AMENDMENT-v0.7 F1 (a): grade names the cooperative may pick for a contract item of the variety; names only, no orchard data.
public sealed record GetGradeSuggestionsQuery(Guid VarietyId) : IQuery<Result<IReadOnlyList<string>>>;
