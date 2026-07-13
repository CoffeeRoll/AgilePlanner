namespace AgilePlanner.Dtos.Planner
{
    /// <summary>A project member's handle on an external communication service (chat …),
    /// resolved live by an <c>IMemberContactProvider</c> plugin — never persisted, so
    /// renames on the service show up on the next fetch.</summary>
    public class MemberContactDto
    {
        /// <summary>Provider key ("mattermost").</summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>Service display name for UI labels ("Mattermost").</summary>
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>The member email the handle was matched by.</summary>
        public string Email { get; set; } = string.Empty;

        /// <summary>The member's current handle on the service.</summary>
        public string Handle { get; set; } = string.Empty;

        /// <summary>Deep link that opens a conversation with the member, when available.</summary>
        public string? Url { get; set; }
    }
}
