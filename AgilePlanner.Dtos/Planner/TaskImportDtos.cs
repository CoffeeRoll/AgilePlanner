using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// The decisions an import needs from a person, as chosen in the preview
    /// (Specs/ImportExport.md).
    /// </summary>
    /// <remarks>
    /// Every field here is EMPTY by default, and empty means the safe answer: drop plugin data for
    /// plugins that are not installed, leave items whose sprint does not exist unassigned, and
    /// create new tasks rather than overwrite existing ones. Nothing in an import happens because
    /// a field was omitted - it happens because somebody named it.
    /// </remarks>
    public class ImportDecisionsDto
    {
        /// <summary>
        /// Contributor keys whose data should be kept even though no plugin here declares
        /// it. Kept data is still filtered the moment the plugin arrives, so this cannot smuggle in
        /// fields a plugin never declared.
        /// </summary>
        public List<string> KeepPluginData { get; set; } = new();

        /// <summary>
        /// Sprint names to CREATE in the target rather than importing their items
        /// unassigned. A sprint invents a schedule and a commitment, so it is never implicit.
        /// </summary>
        public List<string> CreateSprints { get; set; } = new();

        /// <summary>
        /// Item <c>ref</c> in the file -> the id of the existing card it replaces. Only
        /// offered for refs the preview matched; anything else is ignored.
        /// </summary>
        public Dictionary<string, long> Replace { get; set; } = new();
    }

    /// <summary>
    /// An import: the document, plus what the person decided about it.
    /// </summary>
    public class ImportRequestDto
    {
        public TaskExportDocument Document { get; set; } = new();
        public ImportDecisionsDto Decisions { get; set; } = new();
    }

    /// <summary>
    /// What an import WOULD do. Nothing has been written when this is produced.
    /// </summary>
    /// <remarks>
    /// The preview is the whole safety story of this feature: an import is a bulk write, and the
    /// only defence against a file that resolves badly is seeing what it resolves to first. So this
    /// carries the arithmetic (sprint scope, counts) rather than prose, and every degraded
    /// reference appears in <see cref="Attention"/> instead of being applied quietly.
    /// </remarks>
    public class ImportPreviewDto
    {
        public ExportOriginDto? ExportedFrom { get; set; }
        public DateTime? ExportedAt { get; set; }
        public string Mode { get; set; } = "full";

        /// <summary>
        /// Whether the file came from the project it is being imported into, which is what
        /// makes an item's original <c>ref</c> an identity rather than a coincidence.
        /// </summary>
        public bool FromThisProject { get; set; }

        public int ItemCount { get; set; }
        public int CommentCount { get; set; }
        public int LinkCount { get; set; }

        /// <summary>
        /// The item cap, which binds export and import alike.
        /// </summary>
        public int ItemLimit { get; set; }

        /// <summary>
        /// Why this file cannot be imported at all. Non-empty means the Import button is
        /// not offered - a malformed or oversized file is refused before anyone decides anything.
        /// </summary>
        public List<string> Blockers { get; set; } = new();

        /// <summary>
        /// The same sentences with their codes and arguments, so the web client can write them in the
        /// reader's language. Added beside the English rather than in place of it: the DTOs are
        /// part of the plugin contract, where a member changing type is a breaking change.
        /// </summary>
        public List<MessageDto> BlockersCoded { get; set; } = new();

        public int CreateCount { get; set; }
        public int ReplaceCount { get; set; }

        /// <summary>
        /// Items that will join an existing container (an epic of the same name) rather
        /// than creating a second one.
        /// </summary>
        public int JoinCount { get; set; }

        /// <summary>
        /// The refs the newly created items will get here ("AGP-319" to "AGP-460").
        /// </summary>
        public string? FirstNewRef { get; set; }
        public string? LastNewRef { get; set; }

        public List<ImportSprintPlanDto> Sprints { get; set; } = new();
        public List<ImportContainerPlanDto> Containers { get; set; } = new();

        /// <summary>
        /// Items whose original <c>ref</c> still exists here, because the file came from
        /// this project. Replace is offered PRE-SELECTED for these: the ref is a real identity, not
        /// a coincidence of wording. The server still defaults to creating, so a client that agrees
        /// posts them back in <see cref="ImportDecisionsDto.Replace"/> - an import is additive
        /// unless somebody said otherwise.
        /// </summary>
        public List<ImportMatchDto> SameItems { get; set; } = new();

        /// <summary>
        /// Items whose TITLE matches something here. Shown, counted, and still created as
        /// new items unless the person says otherwise.
        /// </summary>
        public List<ImportMatchDto> TitleMatches { get; set; } = new();

        public List<ImportPluginPlanDto> Plugins { get; set; } = new();
        public List<ImportNoticeDto> Attention { get; set; } = new();
    }

    /// <summary>
    /// One sprint named by the file, and what joining it costs.
    /// </summary>
    /// <remarks>
    /// Stated as arithmetic ("+14 pts, 20 -> 34") because a sprint with 20 points committed that
    /// gains 14 is a different sprint, and that is a decision a team lead makes rather than a note
    /// they read afterwards.
    /// </remarks>
    public class ImportSprintPlanDto
    {
        public string Name { get; set; } = string.Empty;
        public bool ExistsHere { get; set; }

        /// <summary>
        /// "join", "create", or "unassigned" (the default when it does not exist here).
        /// </summary>
        public string Action { get; set; } = "unassigned";

        /// <summary>
        /// Points this import adds to it.
        /// </summary>
        public int AddedPoints { get; set; }

        /// <summary>
        /// Points already committed to it here; null when it does not exist here.
        /// </summary>
        public int? CurrentPoints { get; set; }

        public int ItemCount { get; set; }
    }

    /// <summary>
    /// A container item in the file (an epic, or any container-typed item) and whether it
    /// joins one of the same name here instead of creating a second.
    /// </summary>
    public class ImportContainerPlanDto
    {
        public string Ref { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public bool ExistsHere { get; set; }
        public long? ExistingCardId { get; set; }

        /// <summary>
        /// "join" or "create".
        /// </summary>
        public string Action { get; set; } = "create";

        /// <summary>
        /// Items in the file that land inside it.
        /// </summary>
        public int AddedItemCount { get; set; }
    }

    /// <summary>
    /// An incoming item that matches something already here, by ref or by title.
    /// </summary>
    /// <remarks>
    /// A TITLE match is reported, never acted on: titles collide honestly - "Update documentation"
    /// and "Fix flaky test" recur for years across unrelated work - and merging two different tasks
    /// is the one mistake in an import that deleting something cannot undo.
    ///
    /// A REF match, when the file came from this same project, is different: the ref is an identity
    /// rather than a coincidence, so replace is safe to offer as the pre-selected answer.
    /// </remarks>
    public class ImportMatchDto
    {
        public string Ref { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public long ExistingCardId { get; set; }
        public string ExistingRef { get; set; } = string.Empty;

        /// <summary>
        /// "create" (the default) or "replace" when the person chose it.
        /// </summary>
        public string Action { get; set; } = "create";
    }

    /// <summary>
    /// One plugin named in the file's manifest, and what happens to its data here.
    /// </summary>
    public class ImportPluginPlanDto
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The version that produced the data, so "install this and import again" is
        /// something a person can act on rather than a dead end.
        /// </summary>
        public string? Version { get; set; }

        /// <summary>
        /// Installed AND enabled for this project - the only condition under which data
        /// can be filtered against declared fields, which is the condition for storing it.
        /// </summary>
        public bool Installed { get; set; }

        /// <summary>
        /// "import", "drop" (the default for an absent plugin), or "keep".
        /// </summary>
        public string Action { get; set; } = "drop";

        /// <summary>
        /// Items in the file carrying data for it.
        /// </summary>
        public int ItemCount { get; set; }
    }

    /// <summary>
    /// One thing the import degraded, aggregated by kind so the preview reads as a short
    /// list rather than one line per item.
    /// </summary>
    public class ImportNoticeDto
    {
        /// <summary>
        /// type | state | sprint | assignee | parent | epic | link | linkType | plugin.
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// The same sentence with its code and arguments, so the web client can write it in the
        /// reader's language. Added beside the English rather than in place of it: the DTOs are
        /// part of the plugin contract, where a member changing type is a breaking change.
        /// </summary>
        public MessageDto MessageCoded { get; set; } = new();

        /// <summary>
        /// How many items it affected.
        /// </summary>
        public int Count { get; set; }
    }

    /// <summary>
    /// What an import actually did.
    /// </summary>
    public class ImportResultDto
    {
        public int Created { get; set; }
        public int Replaced { get; set; }
        public int Joined { get; set; }

        /// <summary>
        /// The range the created items got ("AGP-319" to "AGP-460").
        /// </summary>
        public string? FirstRef { get; set; }
        public string? LastRef { get; set; }

        /// <summary>
        /// Every card the import created or changed, so the client can offer "view them".
        /// </summary>
        public List<long> CardIds { get; set; } = new();

        /// <summary>
        /// The same degradations the preview listed, as they actually happened.
        /// </summary>
        public List<ImportNoticeDto> Notices { get; set; } = new();
    }
}
