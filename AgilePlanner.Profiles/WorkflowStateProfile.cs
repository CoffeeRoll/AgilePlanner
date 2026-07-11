using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class WorkflowStateProfile : Profile
    {
        public WorkflowStateProfile()
        {
            CreateMap<WorkflowState, WorkflowStateDto>();
        }
    }
}
