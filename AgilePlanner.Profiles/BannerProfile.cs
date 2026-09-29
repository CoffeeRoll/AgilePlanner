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
            CreateMap<Banner, BannerDto>();
        }
    }
}
