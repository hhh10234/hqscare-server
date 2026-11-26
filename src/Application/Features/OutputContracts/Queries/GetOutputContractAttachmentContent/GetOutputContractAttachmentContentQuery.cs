using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;

public sealed record GetOutputContractAttachmentContentQuery(Guid Id, Guid AttachmentId) : IRequest<Result<AttachmentContent>>;
