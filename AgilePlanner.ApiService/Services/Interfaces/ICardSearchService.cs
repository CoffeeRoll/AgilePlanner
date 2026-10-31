using AgilePlanner.Dtos.Search;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// Advanced search over work items: the search syntax or a filter, in and out
    /// (Specs/AdvancedSearch.md).
    /// </summary>
    public interface ICardSearchService
    {
        /// <summary>
        /// Runs a search within projects the caller may already read.
        /// </summary>
        /// <param name="userId">The person searching, who is what <c>me</c> means.</param>
        /// <param name="projectIds">The readable scope, checked by the caller. Nothing outside it is
        /// looked up or returned.</param>
        /// <exception cref="Errors.ApiErrorException">When the search does not read, names something
        /// that is not there, or runs too long.</exception>
        Task<CardSearchResultDto> SearchAsync(CardSearchRequestDto request, Guid? userId, IReadOnlyCollection<long> projectIds);

        /// <summary>
        /// Reads search text into a search over the scope, without running it: for a caller that
        /// runs it its own way, such as an export taking every match.
        /// </summary>
        /// <param name="timeZone">The IANA time zone "today" means. Null means UTC.</param>
        /// <exception cref="Errors.ApiErrorException">When the search does not read, or names
        /// something that is not there.</exception>
        Task<Repositories.Search.CardSearch> PrepareAsync(
            string? query, string? timeZone, Guid? userId, IReadOnlyCollection<long> projectIds);
    }
}
