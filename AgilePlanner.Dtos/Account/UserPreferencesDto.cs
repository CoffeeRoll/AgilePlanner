using System.Collections.Generic;

namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// The requesting user's preferences, as the API exposes them.
    /// </summary>
    public class UserPreferencesDto
    {
        /// <summary>
        /// The locale this user chose, or null when they have not chosen one.
        /// </summary>
        /// <remarks>
        /// Null is meaningful rather than a gap. It tells the client to negotiate from the browser,
        /// instead of this API inventing a default it would then have to keep in step with
        /// <c>navigator.languages</c> (Specs/Internationalization.md 5.1).
        /// </remarks>
        public string? Locale { get; set; }

        /// <summary>
        /// The locales this deployment can render.
        /// </summary>
        /// <remarks>
        /// Sent with the preferences so the client has one source for both the choice and the
        /// choices, rather than a second list to drift from the server's.
        /// </remarks>
        public IReadOnlyList<string> SupportedLocales { get; set; } = [];
    }
}
