using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using System;
using System.Linq;

namespace AgilePlanner.Profiles
{
    public class ProjectProfile : Profile
    {
        public ProjectProfile()
        {
            CreateMap<Project, ProjectDto>()
                .ForMember(d => d.DisabledPlugins, o => o.MapFrom(s =>
                    s.DisabledPlugins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()))
                .ForMember(d => d.ParentProjectName, o => o.Ignore())
                .ForMember(d => d.MyRole, o => o.Ignore())
                .ForMember(d => d.IsFavorite, o => o.Ignore())
                .ForMember(d => d.EffectiveArchiveDeletedCards, o => o.Ignore())
                .ForMember(d => d.EffectiveConfirmDirectClose, o => o.Ignore());
            CreateMap<CreateProjectDto, Project>(MemberList.Source);
            // DisabledPlugins is deliberately not copied across: ProjectService reconciles it
            // against the plugins actually loaded, so a straight assignment could persist a name
            // that no longer exists. Excused on both sides rather than silently unmapped.
            CreateMap<UpdateProjectDto, Project>(MemberList.Source)
                .ForMember(d => d.DisabledPlugins, o => o.Ignore())
                .ForSourceMember(s => s.DisabledPlugins, o => o.DoNotValidate());
        }
    }
}
