using AutoMapper;

namespace HQSCare.Application.Features.Varieties.Mapping;

public sealed class VarietyMappingProfile : Profile
{
    public VarietyMappingProfile()
    {
        // The legacy DTO is projected in Infrastructure because its code is stored as an EF shadow property.
    }
}
