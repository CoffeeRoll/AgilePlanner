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
                    s.DisabledPlugins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()));
            CreateMap<CreateProjectDto, Project>();
            CreateMap<UpdateProjectDto, Project>()
                .ForMember(d => d.DisabledPlugins, o => o.Ignore());
        }
    }
}
