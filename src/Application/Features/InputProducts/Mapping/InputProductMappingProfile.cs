using AutoMapper;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputProducts.Mapping;

public sealed class InputProductMappingProfile : Profile
{
    public InputProductMappingProfile()
    {
        CreateMap<InputProductUnit, UnitLinkResponse>()
            .ForCtorParam(nameof(UnitLinkResponse.UnitName), opt => opt.MapFrom(link => link.Unit.Name))
            .ForCtorParam(nameof(UnitLinkResponse.Status), opt => opt.MapFrom(link => link.Unit.Status));
        CreateMap<InputProduct, InputProductResponse>();
    }
}
