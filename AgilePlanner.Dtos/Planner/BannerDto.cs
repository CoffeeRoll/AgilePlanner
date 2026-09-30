using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class BannerDto
    {
        public long Id { get; set; }

        /// <summary>
        /// The project this banner belongs to, or null for an instance-wide one.
        /// </summary>
        public long? ProjectId { get; set; }

        /// <summary>
        /// The project's short key, for the marker that tells a reader a notice is not
        /// instance-wide. Null on a system banner.
        /// </summary>
        public string? ProjectKey { get; set; }

        public List<BannerSegmentDto> Segments { get; set; } = new();

        public string? BackgroundColor { get; set; }

        public bool IsActive { get; set; }

        public bool IsDismissible { get; set; }

        public int SortOrder { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public string CreatedByName { get; set; } = string.Empty;
    }

    public class BannerSegmentDto
    {
        public string Text { get; set; } = string.Empty;

        public string? Color { get; set; }

        public string? Href { get; set; }

        public bool Bold { get; set; }
    }

    /// <summary>
    /// The write shape, used for both create and update. Server-assigned fields (id, timestamps,
    /// author) are absent on purpose: a client that could set them could rewrite the audit.
    /// </summary>
    public class SaveBannerDto
    {
        public required List<BannerSegmentDto> Segments { get; set; }

        public string? BackgroundColor { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Defaults to false so a banner created by a client that omits the field is one nobody
        /// can permanently hide. See Banner.IsDismissible.
        /// </summary>
        public bool IsDismissible { get; set; }

        // NO SortOrder, deliberately. Position is owned by the drag-and-drop ordering and changed
        // only through ReorderBannersDto. If saving carried a position, an editor that no longer
        // shows the field would send whatever it defaulted to and silently move the banner every
        // time somebody fixed a typo.
    }

    /// <summary>
    /// The banner ids in the order they should appear, first to last.
    /// </summary>
    public class ReorderBannersDto
    {
        public required List<long> Ids { get; set; }
    }
}
