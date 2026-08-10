using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ColumnProfile : Profile
    {
        public ColumnProfile()
        {
            CreateMap<BoardColumn, BoardColumnDto>();
            CreateMap<CreateBoardColumnDto, BoardColumn>(MemberList.Source);
            CreateMap<UpdateBoardColumnDto, BoardColumn>(MemberList.Source);
        }
    }
}
