using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class ColumnService(IColumnRepository _columnRepository, IMapper _mapper) : IColumnService
{
    public async Task<BoardColumnDto?> GetDtoAsync(long id)
    {
        var column = await _columnRepository.GetByIdAsync(id);
        return column is null ? null : _mapper.Map<BoardColumnDto>(column);
    }

    public async Task<IReadOnlyList<BoardColumnDto>> GetByBoardAsync(long boardId)
    {
        var columns = await _columnRepository.GetByBoardAsync(boardId);
        return columns.Select(_mapper.Map<BoardColumnDto>).ToList();
    }

    public async Task<BoardColumnDto> AddAsync(CreateBoardColumnDto dto)
    {
        var column = _mapper.Map<BoardColumn>(dto);
        // A column represents a workflow state; unless mapped explicitly it represents
        // the state named after itself.
        column.MappedState = string.IsNullOrWhiteSpace(dto.MappedState) ? column.Name : dto.MappedState.Trim();
        column = await _columnRepository.AddAsync(column);
        return _mapper.Map<BoardColumnDto>(column);
    }

    public async Task<BoardColumnDto?> UpdateAsync(long id, UpdateBoardColumnDto dto)
    {
        var column = await _columnRepository.GetByIdAsync(id);
        if (column is null)
        {
            return null;
        }

        column.Name = dto.Name;
        column.Position = dto.Position;
        column.WipLimit = dto.WipLimit;
        if (!string.IsNullOrWhiteSpace(dto.MappedState))
        {
            column.MappedState = dto.MappedState.Trim();
        }

        column = await _columnRepository.UpdateAsync(column);
        return _mapper.Map<BoardColumnDto>(column);
    }

    public Task<bool> DeleteAsync(long id) => _columnRepository.DeleteAsync(id);
}
