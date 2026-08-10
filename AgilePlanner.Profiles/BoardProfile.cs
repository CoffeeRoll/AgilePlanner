using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class BoardProfile : Profile
    {
        public BoardProfile()
        {
            CreateMap<Board, BoardDto>();
            CreateMap<CreateBoardDto, Board>(MemberList.Source);
            CreateMap<UpdateBoardDto, Board>(MemberList.Source);
        }
    }
}
