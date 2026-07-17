using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AutoMapper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class UserService(IUserRepository _userRepository, IMapper _mapper) : IUserService
{
    public async Task<UserDto?> GetDtoAsync(Guid id)
    {
        var user = await _userRepository.GetByIdAsync(id);
        return user is null ? null : _mapper.Map<UserDto>(user);
    }

    public async Task<UserDto?> GetByIdentityProviderIdAsync(string identityProviderId)
    {
        var user = await _userRepository.GetByIdentityProviderIdAsync(identityProviderId);
        return user is null ? null : _mapper.Map<UserDto>(user);
    }

    public async Task<IReadOnlyList<UserDto>> GetAllAsync()
    {
        var users = await _userRepository.GetAllAsync();
        return users.Select(_mapper.Map<UserDto>).ToList();
    }

    public async Task<IReadOnlyList<UserDto>> SearchAsync(string term, int limit)
    {
        var users = await _userRepository.SearchAsync(term, Math.Clamp(limit, 1, 50));
        return users.Select(_mapper.Map<UserDto>).ToList();
    }

    public async Task<UserDto> AddAsync(CreateUserDto dto)
    {
        var user = _mapper.Map<User>(dto);
        user.Id = Guid.NewGuid();
        user = await _userRepository.AddAsync(user);
        return _mapper.Map<UserDto>(user);
    }

    public async Task<UserDto?> UpdateAsync(Guid id, UpdateUserDto dto)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user is null)
        {
            return null;
        }

        user.Username = dto.Username;
        user.Email = dto.Email;
        user.FirstName = dto.FirstName;
        user.LastName = dto.LastName;
        user.ProfileImageUrl = dto.ProfileImageUrl;

        user = await _userRepository.UpdateAsync(user);
        return _mapper.Map<UserDto>(user);
    }

    public async Task<UserDto?> SetCreatorPermissionsAsync(Guid id, SetUserPermissionsDto dto)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user is null)
        {
            return null;
        }

        user.IsProjectCreator = dto.IsProjectCreator;
        user.IsProgramCreator = dto.IsProgramCreator;

        user = await _userRepository.UpdateAsync(user);
        return _mapper.Map<UserDto>(user);
    }

    public async Task<UserDto?> UpdateProfileAsync(Guid id, UpdateProfileDto dto)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user is null)
        {
            return null;
        }

        user.FirstName = dto.FirstName;
        user.LastName = dto.LastName;
        user.ProfileImageUrl = dto.ProfileImageUrl;

        user = await _userRepository.UpdateAsync(user);
        return _mapper.Map<UserDto>(user);
    }

    public Task<bool> DeleteAsync(Guid id) => _userRepository.DeleteAsync(id);
}
