using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ChecklistProfile : Profile
    {
        public ChecklistProfile()
        {
            CreateMap<CardChecklistItem, ChecklistItemDto>();

            // The card, the position and the done state are the service's to set: a new item goes
            // at the end of the card it was posted to, open.
            CreateMap<CreateChecklistItemDto, CardChecklistItem>(MemberList.Source);
        }
    }
}
