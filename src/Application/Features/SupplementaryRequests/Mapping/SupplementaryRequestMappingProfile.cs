using AutoMapper;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.SupplementaryRequests.Mapping;

public sealed class SupplementaryRequestMappingProfile : Profile
{
    public SupplementaryRequestMappingProfile()
    {
        CreateMap<SupplementaryRequest, SupplementaryRequestDetailResponse>();
    }
}
