using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class ProjectMemberProfile : Profile
    {
        public ProjectMemberProfile()
        {
            // Every user-derived member tolerates a null User. A membership row whose join did not
            // include the user still has to render as a row rather than throw, which is why these
            // fall back to empty rather than relying on AutoMapper's null propagation.
            CreateMap<ProjectMember, ProjectMemberDto>()
                .ForMember(d => d.Username, o => o.MapFrom(m => m.User == null ? "" : m.User.Username))
                .ForMember(d => d.Email, o => o.MapFrom(m => m.User == null ? "" : m.User.Email))
                .ForMember(d => d.ProfileImageUrl, o => o.MapFrom(m => m.User == null ? null : m.User.ProfileImageUrl))
                .ForMember(d => d.Role, o => o.MapFrom(m => (int)m.Role))
                .ForMember(d => d.DisplayName, o => o.MapFrom(m => DisplayName(m.User)));
        }

        /// <summary>
        /// What to call someone: their full name, or their username when no name is recorded.
        /// </summary>
        private static string DisplayName(User? user)
        {
            if (user is null)
            {
                return "";
            }

            var full = $"{user.FirstName} {user.LastName}".Trim();
            return string.IsNullOrWhiteSpace(full) ? user.Username : full;
        }
    }
}
