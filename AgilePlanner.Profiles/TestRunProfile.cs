using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class TestRunProfile : Profile
    {
        public TestRunProfile()
        {
            CreateMap<TestRun, TestRunDto>()
                .ForMember(d => d.RefCode, o => o.MapFrom(r => $"RUN-{r.Number}"))
                .ForMember(d => d.StartedAt, o => o.MapFrom(r => r.CreatedAt))
                .ForMember(d => d.Steps, o => o.MapFrom(r => r.Steps.OrderBy(s => s.Position)))
                // The plan is a second query, and it may have been deleted since the run. The
                // service fills these.
                .ForMember(d => d.PlanRefCode, o => o.Ignore())
                .ForMember(d => d.PlanTitle, o => o.Ignore());

            CreateMap<TestRunStep, TestRunStepDto>();
        }
    }
}
