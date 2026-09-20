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

        public async Task<IReadOnlyDictionary<string, int>> GetLinkCountsForSubjectsAsync(
            long projectId, IReadOnlyCollection<string> subjectUris)
        {
            var result = new Dictionary<string, int>();
            if (subjectUris.Count == 0)
            {
                return result;
            }

            // The subjects' own graph nodes. Entities join the graph lazily, so a subject that has
            // never referenced (or been referenced by) anything simply has no row here.
            var wanted = subjectUris.Distinct().ToList();
            var nodes = await _refs
                .Where(r => r.ProjectId == projectId && wanted.Contains(r.Uri))
                .Select(r => new { r.Id, r.Uri })
                .ToListAsync();
            if (nodes.Count == 0)
            {
                return result;
            }

            var uriByRefId = nodes.ToDictionary(n => n.Id, n => n.Uri);
            var refIds = uriByRefId.Keys.ToList();

            // Every edge touching one of those nodes, in either direction.
            var links = await _links
                .Where(l => refIds.Contains(l.SourceRefId) || refIds.Contains(l.TargetRefId))
                .Select(l => new { l.SourceRefId, l.TargetRefId })
                .ToListAsync();

            foreach (var link in links)
            {
                // Both ends are counted independently: an edge between two subjects in this batch
                // (e.g. REQ-1 referencing REQ-2) is one link for each of them. Self-links would
                // double-count, but AttachAsync rejects those, so they can't exist.
                if (uriByRefId.TryGetValue(link.SourceRefId, out var sourceUri))
                {
                    result[sourceUri] = result.GetValueOrDefault(sourceUri) + 1;
                }
                if (uriByRefId.TryGetValue(link.TargetRefId, out var targetUri))
                {
                    result[targetUri] = result.GetValueOrDefault(targetUri) + 1;
                }
            }
            return result;
        }

        public async Task<IReadOnlyList<ResourceRef>> GetRefsByProviderAsync(long projectId, string provider)
            => await _refs.Where(r => r.ProjectId == projectId && r.Provider == provider).ToListAsync();

        public async Task<IReadOnlyDictionary<string, IReadOnlyList<ResourceRef>>> GetForSubjectsAsync(
            long projectId, IReadOnlyCollection<string> subjectUris)
        {
            var result = new Dictionary<string, IReadOnlyList<ResourceRef>>();
            if (subjectUris.Count == 0)
            {
                return result;
            }

            // The subjects' own nodes. Entities join the graph lazily, so a subject that has never
            // referenced anything simply has no row.
            var wanted = subjectUris.Distinct().ToList();
            var subjects = await _refs
                .Where(r => r.ProjectId == projectId && wanted.Contains(r.Uri))
                .ToListAsync();
            if (subjects.Count == 0)
            {
                return result;
            }

            var uriByRefId = subjects.ToDictionary(s => s.Id, s => s.Uri);
            var subjectIds = uriByRefId.Keys.ToList();
            var links = await _links
                .Where(l => subjectIds.Contains(l.SourceRefId) || subjectIds.Contains(l.TargetRefId))
                .ToListAsync();
            if (links.Count == 0)
            {
                return result;
            }

            // Both ends, including the subjects themselves: a card referencing another exported
            // card is an edge whose far end is also in this batch, and dropping it would lose the
            // most common internal reference there is.
            var endIds = links
                .SelectMany(l => new[] { l.SourceRefId, l.TargetRefId })
                .Where(id => !uriByRefId.ContainsKey(id))
                .Distinct()
                .ToList();
            var others = subjects.Concat(await _refs.Where(r => endIds.Contains(r.Id)).ToListAsync())
                .ToDictionary(r => r.Id);

            foreach (var link in links)
            {
                // An edge between two subjects in the same batch is a reference for each of them,
                // and the "other" end is the one that is not the subject being filled in.
                Add(link.SourceRefId, link.TargetRefId);
                Add(link.TargetRefId, link.SourceRefId);
            }
            return result;

            void Add(long subjectId, long otherId)
            {
                if (!uriByRefId.TryGetValue(subjectId, out var uri) ||
                    !others.TryGetValue(otherId, out var other))
                {
                    return;
                }
                if (!result.TryGetValue(uri, out var list))
                {
                    list = new List<ResourceRef>();
                    result[uri] = list;
                }
                ((List<ResourceRef>)list).Add(other);
            }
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
