using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;

public sealed record GetOutputContractQuery(Guid Id) : IRequest<Result<OutputContractDetailResponse>>;
