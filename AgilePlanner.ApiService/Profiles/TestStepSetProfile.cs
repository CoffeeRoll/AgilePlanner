using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// A step read out of a reusable step set, as one of the steps a test plan runs.
/// </summary>
public class TestStepSetProfile : Profile
{
    public TestStepSetProfile()
    {
        // A set's step is content only. It has no row of its own, so no id, no position in the
        // plan and no set to point back at.
        CreateMap<TestStepSetContent, TestPlanStepDto>()
            .ForMember(d => d.Description, o => o.MapFrom(c => c.Description ?? string.Empty))
            .ForMember(d => d.ExpectedResult, o => o.MapFrom(c => c.ExpectedResult ?? string.Empty))
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.Position, o => o.Ignore())
            .ForMember(d => d.TestStepTemplateId, o => o.Ignore());
    }
}
