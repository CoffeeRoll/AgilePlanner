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

        /// <summary>
        /// The resource refs whose browser <c>Url</c> is one of <paramref name="urls"/>,
        /// keyed by that url - a batched lookup backing IResourceGraph's list enrichment.
        /// </summary>
        Task<IReadOnlyDictionary<string, ResourceRef>> GetRefsByUrlsAsync(
            long projectId, IReadOnlyCollection<string> urls);

        /// <summary>
        /// How many links touch each of the given subject nodes (both edge directions),
        /// keyed by subject URI. Subjects that have no graph node - or none referencing anything -
        /// are simply absent (callers read that as 0). Batched for list enrichment: one pass over
        /// the refs and one over the links, never per subject.
        /// </summary>
        Task<IReadOnlyDictionary<string, int>> GetLinkCountsForSubjectsAsync(
            long projectId, IReadOnlyCollection<string> subjectUris);
        /// <summary>
        /// One project's nodes from a single provider - the set whose cached titles have
        /// to be rebuilt when something they were built from changes.
        /// </summary>
        Task<IReadOnlyList<ResourceRef>> GetRefsByProviderAsync(long projectId, string provider);

        /// <summary>
        /// What each subject node references, keyed by subject URI: the ref at the OTHER end of
        /// every edge touching it, in either direction. Subjects with no node or no edges are
        /// absent.
        /// </summary>
        /// <remarks>
        /// The batched sibling of the per-subject listing in <c>ResourceService</c>, for export
        /// (Specs/ImportExport.md): a file of 300 cards is three queries, not nine hundred.
        /// </remarks>
        Task<IReadOnlyDictionary<string, IReadOnlyList<ResourceRef>>> GetForSubjectsAsync(
            long projectId, IReadOnlyCollection<string> subjectUris);

        Task<ResourceLink?> FindLinkAsync(long sourceRefId, long targetRefId, string relation);
        Task<ResourceLink> AddLinkAsync(ResourceLink link);
        Task<bool> DeleteLinkAsync(long id);
    }
}
