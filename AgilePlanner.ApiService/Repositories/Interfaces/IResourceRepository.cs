using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IResourceRepository
    {
        Task<ResourceRef?> GetRefByIdAsync(long id);
        Task<ResourceRef?> GetRefByUriAsync(long projectId, string uri);
        Task<IReadOnlyList<ResourceRef>> GetRefsByIdsAsync(IReadOnlyList<long> ids);
        Task<ResourceRef> AddRefAsync(ResourceRef reference);
        Task<ResourceRef> UpdateRefAsync(ResourceRef reference);

        Task<ResourceLink?> GetLinkByIdAsync(long id);
        Task<IReadOnlyList<ResourceLink>> GetLinksForRefAsync(long refId);

        /// <summary>The resource refs whose browser <c>Url</c> is one of <paramref name="urls"/>,
        /// keyed by that url — a batched lookup backing IResourceGraph's list enrichment.</summary>
        Task<IReadOnlyDictionary<string, ResourceRef>> GetRefsByUrlsAsync(
            long projectId, IReadOnlyCollection<string> urls);
        Task<ResourceLink?> FindLinkAsync(long sourceRefId, long targetRefId, string relation);
        Task<ResourceLink> AddLinkAsync(ResourceLink link);
        Task<bool> DeleteLinkAsync(long id);
    }
}
