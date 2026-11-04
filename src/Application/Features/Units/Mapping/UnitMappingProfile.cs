using AutoMapper;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Mapping;

public sealed class UnitMappingProfile : Profile
{
    public UnitMappingProfile()
    {
        CreateMap<Unit, UnitDto>();
    }
}
