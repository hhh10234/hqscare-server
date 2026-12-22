using AutoMapper;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Mapping;

public sealed class UnitMappingProfile : Profile
{
    public UnitMappingProfile()
    {
        CreateMap<InputProductUnit, InputProductLinkResponse>()
            .ForCtorParam(nameof(InputProductLinkResponse.ProductName), opt => opt.MapFrom(link => link.InputProduct.ProductName))
            .ForCtorParam(nameof(InputProductLinkResponse.Status), opt => opt.MapFrom(link => link.InputProduct.Status));
        CreateMap<Unit, UnitResponse>();
        CreateMap<Unit, UnitNameOptionResponse>();
    }
}
