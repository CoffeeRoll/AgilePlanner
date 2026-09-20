using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class CommentProfile : Profile
    {
        public CommentProfile()
        {
            CreateMap<CardComment, CardCommentDto>()
                .ForMember(d => d.AuthorName, o => o.MapFrom(s => s.CreatedByName));
            CreateMap<CreateCommentDto, CardComment>(MemberList.Source);
        }
    }
}
