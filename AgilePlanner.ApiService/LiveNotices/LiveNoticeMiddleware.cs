using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// Holds the notices a request raises until it has answered, then sends them if it succeeded.
/// See <see cref="LiveNoticeBuffer"/> for why.
/// </summary>
/// <remarks>
/// A request that answers with an error status, or throws, sends nothing. Its changes may have
/// been rolled back, so there may be nothing new to read, and sending would only make every page
/// open on the project reload for no reason.
/// </remarks>
public sealed class LiveNoticeMiddleware(RequestDelegate _next)
{
    /// <summary>
    /// The header a browser tab names itself in on every request, so the notices its own writes
    /// cause can be told apart from everyone else's.
    /// </summary>
    public const string ClientIdHeader = "X-Client-Id";

    /// <summary>
    /// Longest client id accepted. The web client sends a UUID; anything longer is not one of ours.
    /// </summary>
    private const int MaxClientIdLength = 64;

    public async Task InvokeAsync(HttpContext context, LiveNoticeBuffer notices)
    {
        notices.Hold(ClientId(context.Request));
        try
        {
            await _next(context);
        }
        catch
        {
            notices.Discard();
            throw;
        }

        if (context.Response.StatusCode < StatusCodes.Status400BadRequest)
        {
            notices.Release();
        }
        else
        {
            notices.Discard();
        }
    }

    /// <summary>
    /// The tab's id, when it looks like one. It is echoed to every reader of the project, so a
    /// value that is not a plain id is dropped rather than passed on.
    /// </summary>
    internal static string? ClientId(HttpRequest request)
    {
        var value = request.Headers[ClientIdHeader].ToString();
        if (value.Length is 0 or > MaxClientIdLength)
        {
            return null;
        }
        return value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? value : null;
    }
}
