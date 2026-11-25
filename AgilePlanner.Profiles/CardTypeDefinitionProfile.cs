using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class CardTypeDefinitionProfile : Profile
    {
        public CardTypeDefinitionProfile()
        {
            // Both renames cross a type boundary as well as a name one: the wire carries the
            // card type as a number and its kind as a string, so neither can be conventional.
            CreateMap<CardTypeInfo, CardTypeDefinitionDto>()
                .ForMember(d => d.Type, o => o.MapFrom(t => (int)t.Id))
                .ForMember(d => d.Kind, o => o.MapFrom(t => t.Kind.ToString()))
                .ForMember(d => d.Scope, o => o.MapFrom(t => t.Scope.ToString()));

            CreateMap<HierarchyLevel, HierarchyLevelDto>();
        }
    }
}
