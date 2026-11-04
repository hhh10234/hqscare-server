using AutoMapper;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Varieties.Mapping;

public sealed class VarietyMappingProfile : Profile
{
    public VarietyMappingProfile()
    {
        CreateMap<Variety, VarietyDto>()
            .ForCtorParam(nameof(VarietyDto.FruitTypeName),
                options => options.MapFrom(source => source.FruitType!.Name));
    }
}
