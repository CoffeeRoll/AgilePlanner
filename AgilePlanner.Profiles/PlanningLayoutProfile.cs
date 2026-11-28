using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using System.Linq;

namespace AgilePlanner.Profiles
{
    public class PlanningLayoutProfile : Profile
    {
        public PlanningLayoutProfile()
        {
            // Whether the caller made it depends on who asks, so the service sets it.
            CreateMap<PlanningLayout, PlanningLayoutDto>()
                .ForMember(d => d.Columns, o => o.MapFrom(l => l.Columns.OrderBy(c => c.Position)))
                .ForMember(d => d.IsMine, o => o.Ignore());
            CreateMap<PlanningLayoutColumn, PlanningLayoutColumnDto>();

            // The id, the layout and the place are the service's to set, from the order the columns
            // came in.
            CreateMap<PlanningLayoutColumnDto, PlanningLayoutColumn>(MemberList.Source);
        }
    }
}
