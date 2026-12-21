using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductCategories;

// No client-supplied fields to validate.
public sealed record GetInputProductCategoriesQuery : IQuery<Result<IReadOnlyList<string>>>;
