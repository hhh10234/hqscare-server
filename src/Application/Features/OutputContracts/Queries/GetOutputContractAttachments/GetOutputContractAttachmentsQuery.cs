using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

public sealed record GetOutputContractAttachmentsQuery(Guid Id, int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<AttachmentMetadataResponse>>>, IPaginatedQuery;
