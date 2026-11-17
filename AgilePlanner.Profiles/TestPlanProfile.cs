using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class TestPlanProfile : Profile
    {
        public TestPlanProfile()
        {
            CreateMap<TestPlan, TestPlanDto>()
                .ForMember(d => d.RefCode, o => o.MapFrom(t => $"TST-{t.Number}"))
                // Steps and the run summary are separate queries the service runs when the
                // caller asked for them, so the map leaves them alone rather than guessing.
                .ForMember(d => d.Steps, o => o.Ignore())
                .ForMember(d => d.StepCount, o => o.Ignore())
                .ForMember(d => d.RunCount, o => o.Ignore())
                .ForMember(d => d.LastRunStatus, o => o.Ignore())
                .ForMember(d => d.LastRunAt, o => o.Ignore());

            CreateMap<TestPlanStep, TestPlanStepDto>();
        }
    }
}
