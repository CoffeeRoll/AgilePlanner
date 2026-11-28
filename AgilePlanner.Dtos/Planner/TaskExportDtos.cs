using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A portable set of work items (Specs/ImportExport.md).
    /// </summary>
    /// <remarks>
    /// One rule governs this whole shape: NOTHING here refers to a database id. Every reference is
    /// a natural key a person could read - a name, an email, or a ref that is meaningful only
    /// inside this file - because an id from one project means nothing in another and less in
    /// another deployment. That is what makes the file portable, and what makes it reviewable
    /// before anyone imports it.
    ///
    /// There is deliberately no project assignment. The target is chosen at import, which makes
    /// "back this up" and "move it elsewhere" the same operation.
    /// </remarks>
    public class TaskExportDocument
    {
        public int Schema { get; set; } = 1;
        public DateTime ExportedAt { get; set; }

        /// <summary>
        /// Where this came from. Provenance for a human, and identity for replace: when a
        /// file is imported back into the project it was exported from, an item's original
        /// <see cref="TaskExportItemDto.Ref"/> is a real identity rather than a guess.
        /// </summary>
        public ExportOriginDto? ExportedFrom { get; set; }

        /// <summary>
        /// "full" or "minimal".
        /// </summary>
        public string Mode { get; set; } = "full";

        /// <summary>
        /// What produced the plugin data below, so an importer missing one of these knows
        /// what to install rather than only that something was dropped.
        /// </summary>
        public List<ExportPluginDto> Plugins { get; set; } = new();

        /// <summary>
        /// The vocabulary the items refer to, so an importer can map rather than guess.
        /// </summary>
        public ExportDefinitionsDto Definitions { get; set; } = new();

        public List<TaskExportItemDto> Items { get; set; } = new();
    }

    /// <summary>
    /// What an export carries, as chosen in the export dialog.
    /// </summary>
    /// <remarks>
    /// Two modes rather than a field picker, because they answer different needs: MINIMAL is an
    /// import with nothing to decide (type, title, description, optionally links), and FULL is a
    /// backup. The include flags refine full mode only - in minimal mode everything except links
    /// is off by definition, and honoring a "comments" flag there would produce a third shape
    /// nobody asked for.
    /// </remarks>
    public class TaskExportOptionsDto
    {
        /// <summary>
        /// "full" (the default) or "minimal".
        /// </summary>
        public string Mode { get; set; } = "full";

        public bool Comments { get; set; } = true;

        /// <summary>
        /// Links between exported tasks. The one inclusion that applies in BOTH modes.
        /// </summary>
        public bool Links { get; set; } = true;

        public bool PluginData { get; set; } = true;
        public bool Resources { get; set; } = true;
    }

    /// <summary>
    /// How many items a scope would export, and whether that is more than an import will
    /// accept. The export screen shows this before anyone downloads anything, because a limit that
    /// only binds on the way back in is a limit that produces files the product refuses.
    /// </summary>
    public class TaskExportCountDto
    {
        public int Count { get; set; }
        public int Limit { get; set; }
        public bool WithinLimit { get; set; }
    }

    public class ExportOriginDto
    {
        public string ProjectKey { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
    }

    public class ExportPluginDto
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Version { get; set; }

        /// <summary>
        /// Whether this plugin actually wrote anything on these items. Separates a
        /// suggestion worth acting on from noise about every plugin that happened to be installed.
        /// </summary>
        public bool HasData { get; set; }
    }

    public class ExportDefinitionsDto
    {
        public List<ExportCardTypeDto> CardTypes { get; set; } = new();
        public List<ExportWorkflowStateDto> WorkflowStates { get; set; } = new();
        public List<ExportSprintDto> Sprints { get; set; } = new();
        public List<ExportLinkTypeDto> LinkTypes { get; set; } = new();
    }

    public class ExportCardTypeDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The built-in family (Task, Bug, Story...), which is what a target project can
        /// fall back to when it has no type of this name.
        /// </summary>
        public string? Kind { get; set; }
    }

    public class ExportWorkflowStateDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// New / InProgress / Done. Names differ between projects far more often than
        /// categories do, so this is what a fallback matches on.
        /// </summary>
        public string? Category { get; set; }
    }

    public class ExportSprintDto
    {
        public string Name { get; set; } = string.Empty;
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }

    public class ExportLinkTypeDto
    {
        public string Forward { get; set; } = string.Empty;
        public string? Reverse { get; set; }
    }

    /// <summary>
    /// One work item.
    /// </summary>
    public class TaskExportItemDto
    {
        /// <summary>
        /// Identity WITHIN this file - what parents and links point at - and nowhere
        /// else. Not a claim on the target's numbering: an import renumbers and remaps.
        /// </summary>
        public string Ref { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public string? Body { get; set; }

        /// <summary>
        /// By name, into <see cref="ExportDefinitionsDto.CardTypes"/>.
        /// </summary>
        public string Type { get; set; } = string.Empty;

        public string? State { get; set; }

        /// <summary>
        /// By email: the one user key that survives a move between deployments.
        /// </summary>
        public string? Assignee { get; set; }

        /// <summary>
        /// Attribution as TEXT rather than a user reference. The original author is a
        /// fact about the source; who created the item HERE is the importer.
        /// </summary>
        public string? CreatedByName { get; set; }

        public DateTime? CreatedAt { get; set; }
        public int? StoryPoints { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? DueDate { get; set; }
        public List<string> Tags { get; set; } = new();

        /// <summary>
        /// Refs inside this file. Dropped on import when the target is not present.
        /// </summary>
        public string? Parent { get; set; }
        public string? Epic { get; set; }

        /// <summary>
        /// By name, into <see cref="ExportDefinitionsDto.Sprints"/>.
        /// </summary>
        public string? Sprint { get; set; }

        public List<ExportCommentDto> Comments { get; set; } = new();

        /// <summary>
        /// The card's checklist, in order. Full mode only.
        /// </summary>
        public List<ExportChecklistItemDto> Checklist { get; set; } = new();

        public List<ExportLinkDto> Links { get; set; } = new();
        public List<ExportResourceDto> Resources { get; set; } = new();

        /// <summary>
        /// Namespaced by contributor key, exactly as it is stored. Core does not need to
        /// know what any of it means to carry it.
        /// </summary>
        public Dictionary<string, Dictionary<string, string?>> PluginState { get; set; } = new();
    }

    public class ExportCommentDto
    {
        public string? Author { get; set; }
        public DateTime? CreatedAt { get; set; }
        public string Body { get; set; } = string.Empty;
    }

    public class ExportChecklistItemDto
    {
        public string Title { get; set; } = string.Empty;
        public bool Done { get; set; }
    }

    public class ExportLinkDto
    {
        /// <summary>
        /// The forward label, into <see cref="ExportDefinitionsDto.LinkTypes"/>.
        /// </summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// A ref inside this file. Links pointing outside it are dropped and counted.
        /// </summary>
        public string To { get; set; } = string.Empty;
    }

    public class ExportResourceDto
    {
        public string Provider { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string Uri { get; set; } = string.Empty;
        public string? Url { get; set; }
        public string? Title { get; set; }
    }
}
