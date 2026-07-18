using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class SwimlaneService(ISwimlaneRepository _swimlaneRepository, IMapper _mapper) : ISwimlaneService
{
    public async Task<SwimlaneDto?> GetDtoAsync(long id)
    {
        var swimlane = await _swimlaneRepository.GetByIdAsync(id);
        return swimlane is null ? null : _mapper.Map<SwimlaneDto>(swimlane);
    }

    public async Task<IReadOnlyList<SwimlaneDto>> GetByBoardAsync(long boardId)
    {
        var swimlanes = await _swimlaneRepository.GetByBoardAsync(boardId);
        return swimlanes.Select(_mapper.Map<SwimlaneDto>).ToList();
    }

    public async Task<SwimlaneDto> AddAsync(CreateSwimlaneDto dto)
    {
        var swimlane = _mapper.Map<Swimlane>(dto);
        swimlane = await _swimlaneRepository.AddAsync(swimlane);
        return _mapper.Map<SwimlaneDto>(swimlane);
    }

    public async Task<SwimlaneDto?> UpdateAsync(long id, UpdateSwimlaneDto dto)
    {
        var swimlane = await _swimlaneRepository.GetByIdAsync(id);
        if (swimlane is null)
        {
            return null;
        }

        swimlane.Name = dto.Name;
        swimlane.Position = dto.Position;

        swimlane = await _swimlaneRepository.UpdateAsync(swimlane);
        return _mapper.Map<SwimlaneDto>(swimlane);
    }

    // No minimum here: the implicit General lane always exists, so a board keeps at least
    // one swimlane no matter how many configured lanes are deleted.
    public Task<bool> DeleteAsync(long id) => _swimlaneRepository.DeleteAsync(id);
}
