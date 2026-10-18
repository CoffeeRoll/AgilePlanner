using System.Collections.Generic;

namespace AgilePlanner.Dtos
{
    /// <summary>
    /// A sentence the API sends a user inside a successful response, in a form the web client can
    /// write in the reader's language.
    /// </summary>
    /// <remarks>
    /// The same three parts a coded error's ProblemDetails carries (Specs/Internationalization.md
    /// 8.3), for an explanation that is data rather than a refusal: why a partner app has nowhere
    /// to go, why system health has nothing to show, what an import had to change. The client looks
    /// <see cref="Code"/> up in its catalog with <see cref="Args"/> filled in, and shows
    /// <see cref="Detail"/> when it does not know the code.
    /// </remarks>
    public class MessageDto
    {
        /// <summary>
        /// Dotted and named by area, like the catalog's keys: <c>partnerApps.noAddress</c>.
        /// </summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>
        /// The values the sentence needs: counts as numbers, calendar days as ISO dates, names as given.
        /// </summary>
        public Dictionary<string, object?> Args { get; set; } = new();

        /// <summary>
        /// The English sentence, for logs, scripts and a client that does not know the code.
        /// </summary>
        public string Detail { get; set; } = string.Empty;
    }
}
