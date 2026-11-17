using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class CardLinkProfile : Profile
    {
        public CardLinkProfile()
        {
            // A link stores two card ids. What each card is called, and its ref, come from the
            // cards and their projects, which the service has already loaded for the whole list.
            CreateMap<CardLink, CardLinkDto>()
                .ForMember(d => d.SourceRef, o => o.Ignore())
                .ForMember(d => d.SourceTitle, o => o.Ignore())
                .ForMember(d => d.TargetRef, o => o.Ignore())
                .ForMember(d => d.TargetTitle, o => o.Ignore());
        }
    }
}
