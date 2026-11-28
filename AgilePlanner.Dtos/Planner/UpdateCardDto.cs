using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class UpdateCardDto
    {
        public long? BoardId { get; set; }

        public long? ColumnId { get; set; }

        public long? SwimlaneId { get; set; }

        public long? SprintId { get; set; }

        /// <summary>
        /// The card's parent: the container it sits in, in this project or the program it sits
        /// under. Null for none, in which case <see cref="EpicId"/> and then
        /// <see cref="ProgramEpicId"/> are read instead, for a client that still sends those.
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// The older name for <see cref="ParentId"/>, from when only an epic could be a parent.
        /// </summary>
        public long? EpicId { get; set; }

        /// <summary>
        /// The older name for <see cref="ParentId"/> when the parent was a Program Epic in the
        /// parent program.
        /// </summary>
        public long? ProgramEpicId { get; set; }

        public string? Color { get; set; }

        /// <summary>
        /// Free-form labels. Full-replace; null or omitted clears them.
        /// </summary>
        public List<string>? Tags { get; set; }

        public required string Title { get; set; }

        public string? Description { get; set; }

        /// <summary>
        /// Work item type: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
        /// </summary>
        public int Type { get; set; }

        /// <summary>
        /// Workflow state name; null leaves it unchanged.
        /// </summary>
        public string? State { get; set; }

        public long? Priority { get; set; }

        public long? SortOrder { get; set; }

        public int? StoryPoints { get; set; }

        /// <summary>
        /// The <see cref="CardDto.Version"/> of the card as the caller loaded it. When given,
        /// the save is refused with a 409 if the card has been written since, because this
        /// request replaces every field and would undo that write. Null saves regardless,
        /// as every save did before.
        /// </summary>
        public uint? Version { get; set; }

        /// <summary>
        /// Optional time tracking, in minutes. Full-replace (null clears).
        /// </summary>
        public int? AllocatedMinutes { get; set; }
        public int? SpentMinutes { get; set; }

        /// <summary>
        /// Optional planned start/due dates (timeline planning). Full-replace like
        /// most fields here - clients must round-trip current values.
        /// </summary>
        public DateTime? StartDate { get; set; }
        public DateTime? DueDate { get; set; }

        public Guid? AssignedUserId { get; set; }


        /// <summary>
        /// Plugin-contributed field values, keyed by contributor key then field key
        /// (see ICardFieldContributor). Null leaves plugin state unchanged; only keys of
        /// contributors enabled for the project are accepted. A null value clears the field.
        /// </summary>
        public Dictionary<string, Dictionary<string, string?>>? PluginFields { get; set; }
    }
}
