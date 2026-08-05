using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ResourceRepository(ApplicationDbContext context) : IResourceRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<ResourceRef> _refs = context.Set<ResourceRef>();
        private readonly DbSet<ResourceLink> _links = context.Set<ResourceLink>();

        public Task<ResourceRef?> GetRefByIdAsync(long id)
            => _refs.FirstOrDefaultAsync(r => r.Id == id);

        public Task<ResourceRef?> GetRefByUriAsync(long projectId, string uri)
            => _refs.FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Uri == uri);

        public async Task<IReadOnlyList<ResourceRef>> GetRefsByIdsAsync(IReadOnlyList<long> ids)
            => await _refs.Where(r => ids.Contains(r.Id)).ToListAsync();

        public async Task<ResourceRef> AddRefAsync(ResourceRef reference)
        {
            var added = await _refs.AddAsync(reference);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<ResourceRef> UpdateRefAsync(ResourceRef reference)
        {
            _refs.Update(reference);
            await _context.SaveChangesAsync();
            return reference;
        }

        public Task<ResourceLink?> GetLinkByIdAsync(long id)
            => _links.FirstOrDefaultAsync(l => l.Id == id);

        public async Task<IReadOnlyList<ResourceLink>> GetLinksForRefAsync(long refId)
        {
            return await _links
                .Where(l => l.SourceRefId == refId || l.TargetRefId == refId)
                .OrderBy(l => l.Id)
                .ToListAsync();
        }

        private const string PipelineUriPrefix = "agileplanner://pipeline/";

        public async Task<IReadOnlyDictionary<long, ResourceRef>> GetLinkedJobRefsForPipelinesAsync(
            long projectId, IReadOnlyCollection<long> pipelineIds)
        {
            var result = new Dictionary<long, ResourceRef>();
            if (pipelineIds.Count == 0)
            {
                return result;
            }

            // The pipelines' own graph nodes (by canonical uri) → the AgilePlanner pipeline id.
            var uris = pipelineIds.Select(id => PipelineUriPrefix + id).ToList();
            var pipelineRefs = await _refs
                .Where(r => r.ProjectId == projectId && uris.Contains(r.Uri))
                .Select(r => new { r.Id, r.Uri })
                .ToListAsync();
            if (pipelineRefs.Count == 0)
            {
                return result;
            }
            var pipelineIdByRefId = pipelineRefs.ToDictionary(
                r => r.Id,
                r => long.Parse(r.Uri[PipelineUriPrefix.Length..]));
            var refIds = pipelineIdByRefId.Keys.ToList();

            // Every link touching a pipeline node, in either direction.
            var links = await _links
                .Where(l => refIds.Contains(l.SourceRefId) || refIds.Contains(l.TargetRefId))
                .ToListAsync();
            if (links.Count == 0)
            {
                return result;
            }

            // The "other end" of each link, paired with the pipeline node it hangs off.
            var refIdSet = pipelineIdByRefId.Keys.ToHashSet();
            var pairs = links
                .Select(l => refIdSet.Contains(l.SourceRefId)
                    ? (PipelineRefId: l.SourceRefId, OtherRefId: l.TargetRefId)
                    : (PipelineRefId: l.TargetRefId, OtherRefId: l.SourceRefId))
                .ToList();

            // Keep only the "job"-kind others.
            var otherIds = pairs.Select(p => p.OtherRefId).Distinct().ToList();
            var jobRefs = (await _refs
                .Where(r => otherIds.Contains(r.Id) && r.Kind == "job")
                .ToListAsync())
                .ToDictionary(r => r.Id);

            foreach (var (pipelineRefId, otherRefId) in pairs)
            {
                if (jobRefs.TryGetValue(otherRefId, out var job))
                {
                    var pipelineId = pipelineIdByRefId[pipelineRefId];
                    result.TryAdd(pipelineId, job); // first linked job wins
                }
            }
            return result;
        }

        public async Task<IReadOnlyDictionary<string, ResourceRef>> GetRefsByUrlsAsync(
            long projectId, IReadOnlyCollection<string> urls)
        {
            var result = new Dictionary<string, ResourceRef>();
            if (urls.Count == 0)
            {
                return result;
            }
            var wanted = urls.Distinct().ToList();
            var refs = await _refs
                .Where(r => r.ProjectId == projectId && r.Url != null && wanted.Contains(r.Url))
                .ToListAsync();
            foreach (var r in refs)
            {
                if (r.Url is not null)
                {
                    result.TryAdd(r.Url, r);
                }
            }
            return result;
        }

        public Task<ResourceLink?> FindLinkAsync(long sourceRefId, long targetRefId, string relation)
            => _links.FirstOrDefaultAsync(l =>
                l.SourceRefId == sourceRefId && l.TargetRefId == targetRefId && l.Relation == relation);

        public async Task<ResourceLink> AddLinkAsync(ResourceLink link)
        {
            var added = await _links.AddAsync(link);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<bool> DeleteLinkAsync(long id)
        {
            var link = await GetLinkByIdAsync(id);
            if (link is null)
            {
                return false;
            }
            _links.Remove(link);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
