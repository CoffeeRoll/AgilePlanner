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
                .ForMember(d => d.ParentTitle, o => o.Ignore())
                .ForMember(d => d.ProgramEpicTitle, o => o.Ignore())
                // Numeric type id on the wire; name/color are enriched from the catalog.
                .ForMember(d => d.Type, o => o.MapFrom(c => (int)c.CardTypeId))
                .ForMember(d => d.TypeName, o => o.Ignore())
                .ForMember(d => d.TypeColor, o => o.Ignore())
                // JsonDocument -> raw JSON string for the wire.
                .ForMember(d => d.PluginState, o => o.MapFrom(
                    c => c.PluginState != null ? c.PluginState.RootElement.GetRawText() : null));
            CreateMap<CreateCardDto, Card>()
                .ForMember(d => d.CardTypeId, o => o.MapFrom(s => (long)s.Type));
            CreateMap<UpdateCardDto, Card>()
                .ForMember(d => d.CardTypeId, o => o.MapFrom(s => (long)s.Type));
        }
    }
}
