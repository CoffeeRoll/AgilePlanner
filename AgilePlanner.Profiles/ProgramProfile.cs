using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ProgramProfile : Profile
    {
        public ProgramProfile()
        {
            CreateMap<Project, ProgramChildDto>()
                .ForMember(d => d.ProjectId, o => o.MapFrom(p => p.Id))
                .ForMember(d => d.IsProgram, o => o.MapFrom(p => p.Type == ProjectType.Program));

            CreateMap<Card, ProgramTimelineItemDto>()
                .ForMember(d => d.CardId, o => o.MapFrom(c => c.Id))
                .ForMember(d => d.Type, o => o.MapFrom(c => (int)c.CardTypeId))
                .ForMember(d => d.Completed, o => o.MapFrom(c => c.CompletedAt != null))
                // The owning project's key, the type's color and the progress rolled up from the
                // card's children are worked out across the whole program, by the service.
                .ForMember(d => d.ProjectKey, o => o.Ignore())
                .ForMember(d => d.TypeColor, o => o.Ignore())
                .ForMember(d => d.TimelineMarker, o => o.Ignore())
                .ForMember(d => d.LevelRank, o => o.Ignore())
                .ForMember(d => d.ProgramEpicId, o => o.Ignore())
                .ForMember(d => d.DoneTasks, o => o.Ignore())
                .ForMember(d => d.TotalTasks, o => o.Ignore())
                .ForMember(d => d.RollUpStartDate, o => o.Ignore())
                .ForMember(d => d.RollUpDueDate, o => o.Ignore());
        }
    }
}
