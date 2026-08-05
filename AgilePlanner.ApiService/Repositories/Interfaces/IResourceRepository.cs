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

        /// <summary>For each pipeline (by AgilePlanner id), the linked CI "job" resource — any
        /// provider, either link direction — if one is referenced. For browse last-run enrichment;
        /// batched to avoid per-pipeline lookups.</summary>
        Task<IReadOnlyDictionary<long, ResourceRef>> GetLinkedJobRefsForPipelinesAsync(
            long projectId, IReadOnlyCollection<long> pipelineIds);

        /// <summary>The resource refs whose browser <c>Url</c> is one of <paramref name="urls"/>,
        /// keyed by that url. Used to read a pipeline's OWN provisioned job status by its stored
        /// job url (unambiguous even when other job references are also linked).</summary>
        Task<IReadOnlyDictionary<string, ResourceRef>> GetRefsByUrlsAsync(
            long projectId, IReadOnlyCollection<string> urls);
        Task<ResourceLink?> FindLinkAsync(long sourceRefId, long targetRefId, string relation);
        Task<ResourceLink> AddLinkAsync(ResourceLink link);
        Task<bool> DeleteLinkAsync(long id);
    }
}
