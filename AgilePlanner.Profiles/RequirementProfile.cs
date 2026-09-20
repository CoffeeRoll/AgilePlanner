using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class RequirementProfile : Profile
    {
        public RequirementProfile()
        {
            // RefCode is derived rather than stored: the entity holds only the number, and the
            // prefix is what makes it a reference a person can paste.
            CreateMap<Requirement, RequirementDto>()
                .ForMember(d => d.RefCode, o => o.MapFrom(r => $"REQ-{r.Number}"))
                // Counted by the service from the resource graph, not carried by the entity.
                .ForMember(d => d.LinkCount, o => o.Ignore());
        }
    }
}
