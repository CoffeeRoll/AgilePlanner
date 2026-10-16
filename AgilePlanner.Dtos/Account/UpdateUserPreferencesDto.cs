namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// A replacement for the user's preferences. Each field is the new value, and null clears it.
    /// </summary>
    /// <remarks>
    /// Replaces the whole object rather than patching it. That is only safe because the one client
    /// is the SPA, which ships with this API: a client that predates a later field would send null for
    /// it and clear something it never knew about. Revisit if anything else ever writes preferences.
    /// </remarks>
    public class UpdateUserPreferencesDto
    {
        /// <summary>
        /// One of the deployment's supported locales, in any case. Null or blank clears the choice.
        /// </summary>
        public string? Locale { get; set; }
    }
}
