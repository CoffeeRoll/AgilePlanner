using System.Linq;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    public class UserProfile : Profile
    {
        public UserProfile()
        {
            CreateMap<User, UserDto>()
                .ForMember(d => d.AssignedProjectIds,
                    opt => opt.MapFrom(s => s.Projects.Select(p => p.Id)))
                .ForMember(d => d.IsSystemAdmin, o => o.Ignore());
            CreateMap<CreateUserDto, User>(MemberList.Source)
                .ForMember(d => d.Projects, opt => opt.Ignore());
            CreateMap<UpdateUserDto, User>(MemberList.Source)
                .ForMember(d => d.Projects, opt => opt.Ignore());
        }
    }
}
