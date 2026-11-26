using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

public sealed record GetOutputContractAttachmentsQuery(Guid Id, int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<AttachmentMetadataDto>>>;
