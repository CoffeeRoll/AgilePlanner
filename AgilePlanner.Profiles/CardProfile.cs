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
                .ForMember(d => d.EpicColor, o => o.Ignore())
                .ForMember(d => d.ProgramEpicTitle, o => o.Ignore())
                // JsonDocument → raw JSON string for the wire.
                .ForMember(d => d.PluginState, o => o.MapFrom(
                    c => c.PluginState != null ? c.PluginState.RootElement.GetRawText() : null));
            CreateMap<CreateCardDto, Card>();
            CreateMap<UpdateCardDto, Card>();
        }
    }
}
