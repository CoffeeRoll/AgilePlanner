using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Application-level card-link relations: undeletable built-ins + custom types.
/// </summary>
public class LinkTypeService(ILinkTypeRepository _linkTypes,
    ILogger<LinkTypeService> _logger,
    IMapper _mapper) : ILinkTypeService
{
    public async Task<LinkTypeDto?> GetDtoAsync(long id)
    {
        var type = await _linkTypes.GetByIdAsync(id);
        return type is null ? null : _mapper.Map<LinkTypeDto>(type);
    }

    public async Task<IReadOnlyList<LinkTypeDto>> GetAllAsync()
    {
        var types = await _linkTypes.GetAllAsync();
        return _mapper.Map<List<LinkTypeDto>>(types);
    }

    public async Task<bool> ExistsAsync(long id)
        => await _linkTypes.GetByIdAsync(id) is not null;

    public async Task<LinkTypeDto> AddAsync(CreateLinkTypeDto dto)
    {
        var forward = dto.ForwardLabel.Trim();
        var reverse = string.IsNullOrWhiteSpace(dto.ReverseLabel) ? forward : dto.ReverseLabel.Trim();
        var created = await _linkTypes.AddAsync(new LinkType
        {
            ForwardLabel = forward,
            ReverseLabel = reverse,
            IsBuiltIn = false,
        });
        _logger.LogInformation("Created link type {Id} ({Forward}/{Reverse})", created.Id, forward, reverse);
        return _mapper.Map<LinkTypeDto>(created);
    }

    /// <summary>
    /// Deletes a custom link type. Built-ins are refused by the repository.
    /// </summary>
    public Task<bool> DeleteAsync(long id) => _linkTypes.DeleteAsync(id);

}
