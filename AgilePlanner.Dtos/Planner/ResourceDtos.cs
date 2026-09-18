using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A node in the reference graph: any addressable resource, internal or external.
    /// </summary>
    public class ResourceRefDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public string Provider { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string Uri { get; set; } = string.Empty;
        public string? Url { get; set; }
        public string? ExternalId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Status { get; set; }
        public string? MetadataJson { get; set; }
        public DateTime? LastSyncedAt { get; set; }
    }

    /// <summary>
    /// An edge of the graph seen from one entity's perspective: the relation, which
    /// direction it points, and the resource at the other end.
    /// </summary>
    public class ResourceLinkDto
    {
        public long Id { get; set; }
        public string Relation { get; set; } = "references";

        /// <summary>
        /// "outgoing" = this entity is the source; "incoming" = it is the target.
        /// </summary>
        public string Direction { get; set; } = "outgoing";

        public ResourceRefDto Resource { get; set; } = new();
    }

    /// <summary>
    /// Attach a reference to a card by raw user input (URL, card ref, etc.).
    /// </summary>
    public class AttachResourceDto
    {
        /// <summary>
        /// What the user pasted/typed; provider plugins compete to resolve it.
        /// </summary>
        public required string Input { get; set; }

        /// <summary>
        /// Optional edge label; defaults to "references".
        /// </summary>
        public string? Relation { get; set; }
    }

    /// <summary>
    /// Resolve input to a preview without persisting anything.
    /// </summary>
    public class ResolveResourceRequestDto
    {
        public long ProjectId { get; set; }
        public required string Input { get; set; }
    }

    /// <summary>
    /// A registered resource provider plugin, for provider-agnostic UIs.
    /// </summary>
    public class ResourceProviderDto
    {
        public string Key { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public List<string> Kinds { get; set; } = new();

        /// <summary>
        /// Human hint describing what input this provider understands.
        /// </summary>
        public string InputHint { get; set; } = string.Empty;

        /// <summary>
        /// Browser-facing base URL of the provider's backing service, when it has one
        /// (drives provider-specific UI actions contributed by the provider's frontend plugin).
        /// </summary>
        public string? PublicBaseUrl { get; set; }
    }

    /// <summary>
    /// A reference-search hit: a previewable resource plus the exact input string
    /// that attaches it.
    /// </summary>
    public class ResourceSearchResultDto
    {
        public string Input { get; set; } = string.Empty;
        public ResourceRefDto Resource { get; set; } = new();
    }

    /// <summary>
    /// A resource's renderable body, served live by its provider plugin
    /// (e.g. an external documentation page's markdown rendered in-app).
    /// </summary>
    public class ResourceContentDto
    {
        public string Format { get; set; } = "markdown";
        public string Body { get; set; } = string.Empty;
        public string? Title { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
