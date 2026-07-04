using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class BoardService(
    BoardRepository _boardRepository,
    ProjectRepository _projectRepository,
    ColumnRepository _columnRepository,
    IMapper _mapper,
    ILogger<BoardService> _logger)
{
    public async Task<BoardDto?> GetDtoAsync(long id)
    {
        var board = await _boardRepository.GetByIdAsync(id);
        return board is null ? null : _mapper.Map<BoardDto>(board);
    }

    public async Task<IReadOnlyList<BoardDto>> GetAllAsync()
    {
        var boards = await _boardRepository.GetAllAsync();
        return boards.Select(_mapper.Map<BoardDto>).ToList();
    }

    public async Task<IReadOnlyList<BoardDto>> GetByProjectAsync(long projectId)
    {
        var boards = await _boardRepository.GetByProjectAsync(projectId);
        return boards.Select(_mapper.Map<BoardDto>).ToList();
    }

    public async Task<BoardDto> AddAsync(CreateBoardDto dto, string createdBy)
    {
        var board = new Board
        {
            ProjectId = dto.ProjectId,
            Name = string.IsNullOrWhiteSpace(dto.Name) ? "Board" : dto.Name!.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        };

        board = await _boardRepository.AddAsync(board);

        // Seed the board with template columns appropriate to the project type so it is usable immediately.
        var project = await _projectRepository.GetByIdAsync(dto.ProjectId);
        var columns = BoardTemplates.ColumnsFor(project?.Type ?? ProjectType.Kanban);
        for (var i = 0; i < columns.Count; i++)
        {
            await _columnRepository.AddAsync(new BoardColumn
            {
                BoardId = board.Id,
                Name = columns[i],
                Position = i,
                MappedState = BoardTemplates.MappedStateFor(i, columns.Count, columns[i]),
            });
        }

        _logger.LogInformation("Created board {BoardId} in project {ProjectId}", board.Id, board.ProjectId);

        return _mapper.Map<BoardDto>(board);
    }

    public async Task<BoardDto?> UpdateAsync(long id, UpdateBoardDto dto)
    {
        var board = await _boardRepository.GetByIdAsync(id);
        if (board is null)
        {
            return null;
        }

        board.Name = dto.Name;
        board.UpdatedAt = DateTime.UtcNow;

        board = await _boardRepository.UpdateAsync(board);
        return _mapper.Map<BoardDto>(board);
    }

    public Task<bool> DeleteAsync(long id) => _boardRepository.DeleteAsync(id);
}
