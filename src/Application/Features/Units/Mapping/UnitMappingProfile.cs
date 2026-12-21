using AutoMapper;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Mapping;

public sealed class UnitMappingProfile : Profile
{
    public UnitMappingProfile()
    {
        CreateMap<Unit, UnitResponse>();
        CreateMap<Unit, UnitNameOptionResponse>();
    }
}
