using AgilePlanner.Dtos.Account;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IUserService
    {
        Task<UserDto> AddAsync(CreateUserDto dto);
        Task<bool> DeleteAsync(Guid id);
        Task<IReadOnlyList<UserDto>> GetAllAsync();
        Task<UserDto?> GetByIdentityProviderIdAsync(string identityProviderId);
        Task<UserDto?> GetDtoAsync(Guid id);
        Task<IReadOnlyList<UserDto>> SearchAsync(string term, int limit);
        Task<UserDto?> UpdateAsync(Guid id, UpdateUserDto dto);
        Task<UserDto?> UpdateProfileAsync(Guid id, UpdateProfileDto dto);
        /// <summary>
        /// System-admin assignment of creator permissions.
        /// </summary>
        Task<UserDto?> SetCreatorPermissionsAsync(Guid id, SetUserPermissionsDto dto);
    }
}