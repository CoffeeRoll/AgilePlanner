using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class SprintProfile : Profile
    {
        public SprintProfile()
        {
            CreateMap<Sprint, SprintDto>();
            CreateMap<CreateSprintDto, Sprint>();
            CreateMap<UpdateSprintDto, Sprint>();
            CreateMap<SprintScopeEvent, SprintScopeEventDto>();
        }
    }
}
