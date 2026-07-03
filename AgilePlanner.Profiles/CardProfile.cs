using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class CardProfile : Profile
    {
        public CardProfile()
        {
            // AssignedUserName and CommentCount are enriched by the service, not the entity.
            CreateMap<Card, CardDto>()
                .ForMember(d => d.AssignedUserName, o => o.Ignore())
                .ForMember(d => d.AssignedUserImageUrl, o => o.Ignore())
                .ForMember(d => d.CommentCount, o => o.Ignore())
                .ForMember(d => d.ProjectKey, o => o.Ignore())
                .ForMember(d => d.EpicTitle, o => o.Ignore())
                .ForMember(d => d.EpicColor, o => o.Ignore());
            CreateMap<CreateCardDto, Card>();
            CreateMap<UpdateCardDto, Card>();
        }
    }
}
