using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class CardProfile : Profile
    {
        public CardProfile()
        {
            // AssignedUserName, CommentCount and the checklist counts are enriched by the
            // service, not the entity.
            CreateMap<Card, CardDto>()
                .ForMember(d => d.AssignedUserName, o => o.Ignore())
                .ForMember(d => d.AssignedUserImageUrl, o => o.Ignore())
                .ForMember(d => d.CommentCount, o => o.Ignore())
                .ForMember(d => d.ChecklistDone, o => o.Ignore())
                .ForMember(d => d.ChecklistTotal, o => o.Ignore())
                .ForMember(d => d.ProjectKey, o => o.Ignore())
                // The older names for the parent, worked out from where it is (CardService).
                .ForMember(d => d.EpicId, o => o.Ignore())
                .ForMember(d => d.ProgramEpicId, o => o.Ignore())
                .ForMember(d => d.EpicTitle, o => o.Ignore())
                .ForMember(d => d.EpicColor, o => o.Ignore())
                .ForMember(d => d.ParentTitle, o => o.Ignore())
                .ForMember(d => d.ProgramEpicTitle, o => o.Ignore())
                // Numeric type id on the wire; name/color are enriched from the catalog.
                .ForMember(d => d.Type, o => o.MapFrom(c => (int)c.CardTypeId))
                .ForMember(d => d.TypeName, o => o.Ignore())
                .ForMember(d => d.TypeNameKey, o => o.Ignore())
                .ForMember(d => d.TypeColor, o => o.Ignore())
                // JsonDocument -> raw JSON string for the wire.
                .ForMember(d => d.PluginState, o => o.MapFrom(
                    c => c.PluginState != null ? c.PluginState.RootElement.GetRawText() : null))
                // Card type behaviour comes from the type catalog, not the row.
                .ForMember(d => d.Schedulable, o => o.Ignore())
                .ForMember(d => d.TimelineMarker, o => o.Ignore())
                .ForMember(d => d.CanContainChildren, o => o.Ignore())
                .ForMember(d => d.LevelRank, o => o.Ignore())
                .ForMember(d => d.LevelName, o => o.Ignore())
                .ForMember(d => d.Plannable, o => o.Ignore())
                // Rolled up from children, and the deletion attribution from the audit trail.
                .ForMember(d => d.ItemCount, o => o.Ignore())
                .ForMember(d => d.DoneItemCount, o => o.Ignore())
                .ForMember(d => d.TotalPoints, o => o.Ignore())
                .ForMember(d => d.DonePoints, o => o.Ignore())
                .ForMember(d => d.DeletedByName, o => o.Ignore())
                .ForMember(d => d.DeletedAt, o => o.Ignore());
            // Type is consumed by the CardTypeId expression above; source validation does not
            // follow a MapFrom onto a differently named member, so it is excused by hand.
            // The parent is chosen and checked by CardService, from ParentId or its older names.
            CreateMap<CreateCardDto, Card>(MemberList.Source)
                .ForMember(d => d.CardTypeId, o => o.MapFrom(s => (long)s.Type))
                .ForMember(d => d.ParentId, o => o.Ignore())
                .ForSourceMember(s => s.Type, o => o.DoNotValidate())
                .ForSourceMember(s => s.ParentId, o => o.DoNotValidate())
                .ForSourceMember(s => s.EpicId, o => o.DoNotValidate())
                .ForSourceMember(s => s.ProgramEpicId, o => o.DoNotValidate());
            // PluginFields is applied by CardService, which validates it against each plugin's
            // declared fields before writing - a straight copy here would bypass that.
            CreateMap<UpdateCardDto, Card>(MemberList.Source)
                .ForMember(d => d.CardTypeId, o => o.MapFrom(s => (long)s.Type))
                .ForMember(d => d.ParentId, o => o.Ignore())
                .ForSourceMember(s => s.Type, o => o.DoNotValidate())
                .ForSourceMember(s => s.ParentId, o => o.DoNotValidate())
                .ForSourceMember(s => s.EpicId, o => o.DoNotValidate())
                .ForSourceMember(s => s.ProgramEpicId, o => o.DoNotValidate())
                .ForSourceMember(s => s.PluginFields, o => o.DoNotValidate())
                // What the caller loaded, to be compared with the row. Never copied onto it.
                .ForMember(d => d.Version, o => o.Ignore())
                .ForSourceMember(s => s.Version, o => o.DoNotValidate());
        }
    }
}
