using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class BannerProfile : Profile
    {
        public BannerProfile()
        {
            CreateMap<BannerSegment, BannerSegmentDto>();
            // ProjectKey comes off the navigation so the client can label a project banner
            // without a second request. AutoMapper resolves Project.Key to null for a system
            // banner, where the navigation is null by definition.
            CreateMap<Banner, BannerDto>()
                .ForMember(d => d.ProjectKey, o => o.MapFrom(s => s.Project != null ? s.Project.Key : null));
        }
    }
}
