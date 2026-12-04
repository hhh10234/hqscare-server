using AutoMapper;

namespace HQSCare.Application.Features.FruitTypes.Mapping;

public sealed class FruitTypeMappingProfile : Profile
{
    public FruitTypeMappingProfile()
    {
        // Legacy FruitTypeDto is projected in Infrastructure because the code is not a Domain member.
    }
}
