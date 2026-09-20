using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class SprintProfile : Profile
    {
        public SprintProfile()
        {
            CreateMap<Sprint, SprintDto>()
                .ForMember(d => d.ItemCount, o => o.Ignore())
                .ForMember(d => d.DoneItemCount, o => o.Ignore())
                .ForMember(d => d.TotalPoints, o => o.Ignore())
                .ForMember(d => d.DonePoints, o => o.Ignore());
            CreateMap<CreateSprintDto, Sprint>(MemberList.Source);
            CreateMap<UpdateSprintDto, Sprint>(MemberList.Source);
            CreateMap<SprintScopeEvent, SprintScopeEventDto>();
        }
    }
}
