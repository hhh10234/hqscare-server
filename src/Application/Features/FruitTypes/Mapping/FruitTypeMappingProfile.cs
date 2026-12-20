using AutoMapper;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.FruitTypes.Mapping;

public sealed class FruitTypeMappingProfile : Profile
{
    public FruitTypeMappingProfile()
    {
        CreateMap<FruitType, FruitTypeResponse>();
        CreateMap<FruitType, FruitTypeNameOptionResponse>();
    }
}
