using AutoMapper;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Mapping;

public sealed class DeliveryLotMappingProfile : Profile
{
    public DeliveryLotMappingProfile()
    {
        CreateMap<DeliveryLot, DeliveryLotDetailResponse>()
            .ForMember(d => d.PhiAssessment, opt => opt.Ignore());
    }
}
