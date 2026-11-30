using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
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
            SetsOrder = dto.SetsOrder,
        });
        _logger.LogInformation("Created link type {Id} ({Forward}/{Reverse})", created.Id, forward, reverse);
        return _mapper.Map<LinkTypeDto>(created);
    }

    /// <summary>
    /// Deletes a custom link type. Built-ins are refused by the repository.
    /// </summary>
    public Task<bool> DeleteAsync(long id) => _linkTypes.DeleteAsync(id);

    /// <summary>
    /// Changes whether a type sets an order. Null when there is no such type. The caller checks
    /// <see cref="IsSymmetric"/> first; a symmetric type is not given an order here either way.
    /// </summary>
    public async Task<LinkTypeDto?> UpdateAsync(long id, UpdateLinkTypeDto dto)
    {
        var type = await _linkTypes.GetByIdAsync(id);
        if (type is null)
        {
            return null;
        }
        type.SetsOrder = dto.SetsOrder && !IsSymmetric(type.ForwardLabel, type.ReverseLabel);
        await _linkTypes.UpdateAsync(type);
        _logger.LogInformation("Link type {Id} sets an order: {SetsOrder}", id, type.SetsOrder);
        return _mapper.Map<LinkTypeDto>(type);
    }

    public async Task<IReadOnlySet<long>> GetOrderTypeIdsAsync()
        => (await _linkTypes.GetAllAsync()).Where(t => t.SetsOrder).Select(t => t.Id).ToHashSet();

    /// <summary>
    /// A type that reads the same both ways ("Relates to") has no direction.
    /// </summary>
    public static bool IsSymmetric(string forward, string reverse)
        => string.IsNullOrWhiteSpace(reverse) || string.Equals(forward.Trim(), reverse.Trim(), StringComparison.Ordinal);

}
