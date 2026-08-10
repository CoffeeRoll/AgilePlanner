using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class SwimlaneProfile : Profile
    {
        public SwimlaneProfile()
        {
            CreateMap<Swimlane, SwimlaneDto>();
            CreateMap<CreateSwimlaneDto, Swimlane>(MemberList.Source);
            CreateMap<UpdateSwimlaneDto, Swimlane>(MemberList.Source);
        }
    }
}
