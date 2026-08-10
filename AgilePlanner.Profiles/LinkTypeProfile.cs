using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class LinkTypeProfile : Profile
    {
        public LinkTypeProfile()
        {
            CreateMap<LinkType, LinkTypeDto>();
        }
    }
}
