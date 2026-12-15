using AutoMapper;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Varieties.Mapping;

public sealed class VarietyMappingProfile : Profile
{
    public VarietyMappingProfile()
    {
        CreateMap<Variety, VarietyResponse>()
            .ForCtorParam(nameof(VarietyResponse.FruitTypeName), opt => opt.MapFrom(v => v.FruitType!.Name));
        CreateMap<Variety, VarietyNameOptionResponse>();
    }
}
