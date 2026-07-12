using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IResourceService
    {
        Task<long?> GetProjectIdForCardAsync(long cardId);
        Task<long?> GetProjectIdForRequirementAsync(long requirementId);
        Task<long?> GetProjectIdForTestPlanAsync(long testPlanId);
        Task<long?> GetProjectIdForPipelineAsync(long pipelineId);
        Task<long?> GetProjectIdForLinkAsync(long linkId);
        Task<long?> GetProjectIdForRefAsync(long refId);

        /// <summary>Every reference attached to the card (both edge directions).</summary>
        Task<IReadOnlyList<ResourceLinkDto>> GetForCardAsync(long cardId, CancellationToken ct);

        /// <summary>Every reference attached to the requirement (both edge directions).</summary>
        Task<IReadOnlyList<ResourceLinkDto>> GetForRequirementAsync(long requirementId, CancellationToken ct);
        Task<IReadOnlyList<ResourceLinkDto>> GetForTestPlanAsync(long testPlanId, CancellationToken ct);

        /// <summary>Every reference attached to the pipeline (both edge directions).</summary>
        Task<IReadOnlyList<ResourceLinkDto>> GetForPipelineAsync(long pipelineId, CancellationToken ct);

        /// <summary>Resolves the input and links it to the card; null when nothing could
        /// resolve it. Idempotent: re-attaching the same resource returns the existing edge.</summary>
        Task<ResourceLinkDto?> AttachToCardAsync(long cardId, AttachResourceDto dto, string createdBy, CancellationToken ct);

        /// <summary>Same as <see cref="AttachToCardAsync"/> but the source is a requirement.</summary>
        Task<ResourceLinkDto?> AttachToRequirementAsync(long requirementId, AttachResourceDto dto, string createdBy, CancellationToken ct);
        Task<ResourceLinkDto?> AttachToTestPlanAsync(long testPlanId, AttachResourceDto dto, string createdBy, CancellationToken ct);

        /// <summary>Same as <see cref="AttachToCardAsync"/> but the source is a pipeline.</summary>
        Task<ResourceLinkDto?> AttachToPipelineAsync(long pipelineId, AttachResourceDto dto, string createdBy, CancellationToken ct);

        Task<bool> DetachAsync(long linkId);

        /// <summary>Resolves input to a preview without persisting anything.</summary>
        Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct);

        /// <summary>Typeahead search across all provider plugins; hits carry ready-to-attach input.</summary>
        Task<IReadOnlyList<ResourceSearchResultDto>> SearchAsync(long projectId, string query, CancellationToken ct);

        /// <summary>Re-reads live metadata for a ref through its provider.</summary>
        Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct);

        /// <summary>The ref's live body via its provider (e.g. wiki page markdown); null when
        /// the provider has no content concept or it is unavailable.</summary>
        Task<ResourceContentDto?> GetContentAsync(long refId, CancellationToken ct);

        /// <summary>Ensures the requirement has a wiki page (created under
        /// "{project-key}/requirements/req-{n}" and seeded with the requirement's markdown),
        /// attaches it as a reference, and returns its view/edit links. Null when the wiki
        /// integration is unavailable.</summary>
        Task<WikiPageLinkDto?> PublishRequirementToWikiAsync(long requirementId, string createdBy, CancellationToken ct);

        IReadOnlyList<ResourceProviderDto> GetProviders(long? projectId = null);
    }
}
