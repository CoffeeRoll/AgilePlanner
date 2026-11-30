using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class DependencyGraphProfile : Profile
    {
        public DependencyGraphProfile()
        {
            // A node's ref, type, parent title and assignee name come from other rows, which the
            // graph service has already loaded for every card at once; where the card sits in the
            // graph is the service's to say.
            CreateMap<Card, DependencyCardDto>()
                .ForMember(d => d.IsDone, o => o.MapFrom(s => s.CompletedAt != null))
                .ForMember(d => d.Ref, o => o.Ignore())
                .ForMember(d => d.TypeName, o => o.Ignore())
                .ForMember(d => d.TypeNameKey, o => o.Ignore())
                .ForMember(d => d.TypeColor, o => o.Ignore())
                .ForMember(d => d.LevelRank, o => o.Ignore())
                .ForMember(d => d.ParentTitle, o => o.Ignore())
                .ForMember(d => d.AssignedUserName, o => o.Ignore())
                .ForMember(d => d.InScope, o => o.Ignore())
                .ForMember(d => d.Listed, o => o.Ignore())
                .ForMember(d => d.HiddenLinks, o => o.Ignore());

            // The project key and a sprint's place in its project's order are worked out from the
            // project's other sprints.
            CreateMap<Sprint, DependencySprintDto>()
                .ForMember(d => d.Status, o => o.MapFrom(s => (int)s.Status))
                .ForMember(d => d.ProjectKey, o => o.Ignore())
                .ForMember(d => d.Ordinal, o => o.Ignore());
        }
    }
}
