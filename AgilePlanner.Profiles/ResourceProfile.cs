using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ResourceProfile : Profile
    {
        public ResourceProfile()
        {
            CreateMap<ResourceRef, ResourceRefDto>();

            // A link joins two resources. Which one is "the other end", and so which way the
            // link points, depends on the resource it is being listed for.
            CreateMap<ResourceLink, ResourceLinkDto>()
                .ForMember(d => d.Direction, o => o.Ignore())
                .ForMember(d => d.Resource, o => o.Ignore());
        }
    }
}
