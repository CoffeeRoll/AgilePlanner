using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class PlanProfile : Profile
    {
        public PlanProfile()
        {
            // The ref and the sprint's name are looked up across the plan by the service.
            CreateMap<Card, PlanItemDto>()
                .ForMember(d => d.Ref, o => o.Ignore())
                .ForMember(d => d.SprintName, o => o.Ignore());
        }
    }
}
