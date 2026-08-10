using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.TestManagement;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class TestStepTemplateProfile : Profile
    {
        public TestStepTemplateProfile()
        {
            CreateMap<TestStepTemplate, TestStepTemplateDto>()
                .ForMember(d => d.RefCode, o => o.MapFrom(t => $"SET-{t.Number}"))
                // How many plans use this set is a query over plans, not a column here.
                .ForMember(d => d.UsedByPlanCount, o => o.Ignore());
        }
    }
}
