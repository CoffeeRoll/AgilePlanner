using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class WorkflowStateProfile : Profile
    {
        public WorkflowStateProfile()
        {
            // The entity now stores the type id (CardTypeId); the DTO's CardType field carries it.
            CreateMap<WorkflowState, WorkflowStateDto>()
                .ForMember(d => d.CardType, o => o.MapFrom(s => (int)s.CardTypeId));
        }
    }
}
