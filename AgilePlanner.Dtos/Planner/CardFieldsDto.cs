using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One plugin's contributed card fields (see ICardFieldContributor in the SDK).
    /// </summary>
    public class CardFieldContributorDto
    {
        /// <summary>
        /// Contributor key - namespaces values in the card's plugin state.
        /// </summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>
        /// Section heading for the editor (the contributing plugin's display name).
        /// </summary>
        public string ProviderName { get; set; } = string.Empty;

        public List<CardFieldDefinitionDto> Fields { get; set; } = new();
    }

    public class CardFieldDefinitionDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// "text" | "number" | "date" | "select".
        /// </summary>
        public string Type { get; set; } = "text";

        /// <summary>
        /// Choices for a "select" field.
        /// </summary>
        public List<string>? Options { get; set; }

        public string? Placeholder { get; set; }
    }
}
