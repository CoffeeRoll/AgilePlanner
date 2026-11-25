using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    /// <summary>
    /// Entities to the portable export shape (Specs/ImportExport.md).
    /// </summary>
    /// <remarks>
    /// The profile owns the SHAPE - renames, and the flattening of a built-in card type to its
    /// family name. It does not own the references, and that split is the point: every member
    /// ignored here (type name, assignee email, sprint name, parent and epic refs, comments, links,
    /// resources, plugin state) is a natural key that has to be looked up or resolved against the
    /// rest of the file, which is enrichment and belongs in the service. A profile that reached for
    /// a database to fill those in would surprise people.
    /// </remarks>
    public class TaskExportProfile : Profile
    {
        public TaskExportProfile()
        {
            CreateMap<Card, TaskExportItemDto>()
                .ForMember(d => d.Body, o => o.MapFrom(c => c.Description))
                // Identity inside the file, and every cross-reference: resolved by the service
                // against the exported set, because a ref to something outside it means nothing.
                .ForMember(d => d.Ref, o => o.Ignore())
                .ForMember(d => d.Parent, o => o.Ignore())
                .ForMember(d => d.Epic, o => o.Ignore())
                .ForMember(d => d.Links, o => o.Ignore())
                // Natural keys the service looks up: the type's name, the assignee's email, the
                // sprint's name.
                .ForMember(d => d.Type, o => o.Ignore())
                .ForMember(d => d.Assignee, o => o.Ignore())
                .ForMember(d => d.Sprint, o => o.Ignore())
                // Fetched per card, and only in full mode.
                .ForMember(d => d.Comments, o => o.Ignore())
                .ForMember(d => d.Checklist, o => o.Ignore())
                .ForMember(d => d.Resources, o => o.Ignore())
                // Read out of the card's JSON document by the service; the stored shape and the
                // exported one are different types with the same meaning.
                .ForMember(d => d.PluginState, o => o.Ignore());

            // Authorship as TEXT. The original author is a fact about the source deployment, not a
            // user reference the target could resolve.
            CreateMap<CardComment, ExportCommentDto>()
                .ForMember(d => d.Author, o => o.MapFrom(c => c.CreatedByName));

            // Order is the list's own order in the file, so the position is not written.
            CreateMap<CardChecklistItem, ExportChecklistItemDto>()
                .ForMember(d => d.Done, o => o.MapFrom(i => i.IsDone));

            CreateMap<Sprint, ExportSprintDto>();

            CreateMap<LinkType, ExportLinkTypeDto>()
                .ForMember(d => d.Forward, o => o.MapFrom(t => t.ForwardLabel))
                .ForMember(d => d.Reverse, o => o.MapFrom(t => t.ReverseLabel));

            CreateMap<ResourceRef, ExportResourceDto>();

            // Kind is the BUILT-IN FAMILY (Task, Bug, Story...), which is what a target project can
            // fall back to when it has no type of this name - not CardTypeInfo.Kind, which says
            // whether it is work, a bucket or a marker and would tell an importer nothing about
            // which type to use.
            CreateMap<CardTypeInfo, ExportCardTypeDto>()
                .ForMember(d => d.Kind, o => o.MapFrom(t => t.Type.HasValue ? t.Type.Value.ToString() : null));
        }
    }
}
