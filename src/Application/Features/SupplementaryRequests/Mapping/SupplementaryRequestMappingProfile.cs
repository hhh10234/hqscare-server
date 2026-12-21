using AutoMapper;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.SupplementaryRequests.Mapping;

public sealed class SupplementaryRequestMappingProfile : Profile
{
    public SupplementaryRequestMappingProfile()
    {
        CreateMap<SupplementaryRequest, SupplementaryRequestDetailResponse>()
            .ForMember(response => response.OutputContractId, options => options.MapFrom(request => request.ContractItem!.OutputContractId))
            .ForMember(response => response.HasDeliveryLots, options => options.MapFrom(request => request.DeliveryLots.Any()));
    }
}
