using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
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
    IBoardRepository _boardRepository,
    IProjectRepository _projectRepository,
    IColumnRepository _columnRepository,
    ISprintRepository _sprintRepository,
    IMapper _mapper,
    ILogger<BoardService> _logger) : IBoardService
{
    /// <summary>
    /// Returns the sprint's own board (its columns), creating it on first access -
    /// copying the project board's columns, or the type template as a fallback. Each sprint
    /// board is independent, so editing one sprint's columns never affects another's.
    /// </summary>
    public async Task<BoardDto?> GetOrCreateForSprintAsync(long sprintId, string createdBy)
    {
        var existing = await _boardRepository.GetBySprintAsync(sprintId);
        if (existing is not null)
        {
            return _mapper.Map<BoardDto>(existing);
        }

        var sprint = await _sprintRepository.GetByIdAsync(sprintId);
        if (sprint is null)
        {
            return null;
        }

        var board = await _boardRepository.AddAsync(new Board
        {
            ProjectId = sprint.ProjectId,
            SprintId = sprintId,
            Name = sprint.Name,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        // Seed the sprint board's columns from the project board (so it matches the project's
        // current workflow), falling back to the type template.
        var projectBoard = (await _boardRepository.GetByProjectAsync(sprint.ProjectId)).FirstOrDefault(b => b.SprintId is null);
        var sourceCols = projectBoard is null ? null : await _columnRepository.GetByBoardAsync(projectBoard.Id);
        if (sourceCols is { Count: > 0 })
        {
            foreach (var c in sourceCols.OrderBy(c => c.Position))
            {
                await _columnRepository.AddAsync(new BoardColumn
                {
                    BoardId = board.Id,
                    Name = c.Name,
                    Position = c.Position,
                    WipLimit = c.WipLimit,
                    MappedState = c.MappedState,
                });
            }
        }
        else
        {
            var project = await _projectRepository.GetByIdAsync(sprint.ProjectId);
            var cols = BoardTemplates.ColumnsFor(project?.Type ?? ProjectType.Kanban);
            for (var i = 0; i < cols.Count; i++)
            {
                await _columnRepository.AddAsync(new BoardColumn
                {
                    BoardId = board.Id,
                    Name = cols[i],
                    Position = i,
                    MappedState = BoardTemplates.MappedStateFor(i, cols.Count, cols[i]),
                });
            }
        }

        _logger.LogInformation("Created board {BoardId} for sprint {SprintId}", board.Id, sprintId);
        return _mapper.Map<BoardDto>(board);
    }

    public async Task<BoardDto?> GetDtoAsync(long id)
    {
        var board = await _boardRepository.GetByIdAsync(id);
        return board is null ? null : _mapper.Map<BoardDto>(board);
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
