using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Resources;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ResourceProfile : Profile
    {
        public ResourceProfile()
        {
            CreateMap<ResourceRef, ResourceRefDto>();
        }
    }
}
