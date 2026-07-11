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

public class CommentService(ICommentRepository _commentRepository, IMapper _mapper, ILogger<CommentService> _logger) : ICommentService
{
    public async Task<IReadOnlyList<CardCommentDto>> GetByCardAsync(long cardId)
    {
        var comments = await _commentRepository.GetByCardAsync(cardId);
        return comments.Select(_mapper.Map<CardCommentDto>).ToList();
    }

    public async Task<CardCommentDto> AddAsync(CreateCommentDto dto, string createdBy)
    {
        var comment = _mapper.Map<CardComment>(dto);
        comment.CreatedAt = DateTime.UtcNow;
        comment.UpdatedAt = DateTime.UtcNow;
        comment.CreatedByName = createdBy;

        comment = await _commentRepository.AddAsync(comment);
        _logger.LogInformation("Added comment {CommentId} to card {CardId}", comment.Id, comment.CardId);
        return _mapper.Map<CardCommentDto>(comment);
    }

    public async Task<long?> GetCardIdAsync(long commentId)
        => (await _commentRepository.GetByIdAsync(commentId))?.CardId;

    public Task<bool> DeleteAsync(long id) => _commentRepository.DeleteAsync(id);
}
