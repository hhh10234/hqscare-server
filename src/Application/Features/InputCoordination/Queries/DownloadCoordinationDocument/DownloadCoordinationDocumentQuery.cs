using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.DownloadCoordinationDocument;

public sealed record DownloadCoordinationDocumentQuery(string TargetType, Guid TargetId, Guid Id)
    : IQuery<Result<CoordinationDocumentDownloadResponse>>;
