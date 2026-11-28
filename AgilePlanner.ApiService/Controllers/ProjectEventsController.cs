using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The live stream of a project's changes (Specs/SSE.md): one per open project tab, carrying
/// notices that name what changed so the page can reload it.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/events")]
public class ProjectEventsController(IProjectMemberService _members, LiveNoticeHub _hub) : PlannerControllerBase
{
    /// <summary>
    /// How long a stream may go without writing before it sends a heartbeat. Well inside the
    /// shortest idle limit on the way to the browser, nginx's 60 seconds.
    /// </summary>
    internal static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The longest a stream stays open, however long the reader's token lives. Reconnecting is
    /// what checks their access again.
    /// </summary>
    internal static readonly TimeSpan LongestStream = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Opens the stream for a reader who can read the project.
    /// </summary>
    /// <remarks>
    /// The stream ends when the reader's access token expires, and the page reconnects with a
    /// fresh one, so access removed while it is open lasts no longer than the token. Losing a
    /// membership closes it sooner.
    /// </remarks>
    [HttpGet]
    public async Task<IResult> Stream(long projectId)
    {
        var userId = await _members.ResolveUserIdAsync(User);
        if (userId is null || !await _members.CanAccessAsync(projectId, userId.Value))
        {
            return TypedResults.Forbid();
        }

        var stream = _hub.Open(projectId, userId.Value)
            ?? throw new ApiErrorException(RequestErrors.TooMany(), StatusCodes.Status429TooManyRequests);

        // nginx honors this per response, so the stream is passed through as it is written even
        // where its configuration buffers everything else.
        Response.Headers["X-Accel-Buffering"] = "no";
        Response.Headers.CacheControl = "no-cache";
        return TypedResults.ServerSentEvents(
            ReadAsync(stream, Lifetime(User, DateTimeOffset.UtcNow), HttpContext.RequestAborted));
    }

    /// <summary>
    /// How long a stream may stay open: until the reader's token expires, and never longer than
    /// <see cref="LongestStream"/>.
    /// </summary>
    internal static TimeSpan Lifetime(ClaimsPrincipal user, DateTimeOffset now)
    {
        var expires = long.TryParse(user.FindFirst("exp")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : now + LongestStream;
        var left = expires - now;
        if (left > LongestStream)
        {
            return LongestStream;
        }
        return left > TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1);
    }

    private static async IAsyncEnumerable<SseItem<string>> ReadAsync(
        LiveStream stream, TimeSpan lifetime, [EnumeratorCancellation] CancellationToken cancel)
    {
        using (stream)
        using (var timeUp = CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            timeUp.CancelAfter(lifetime);
            await foreach (var message in stream.ReadAsync(Heartbeat, timeUp.Token))
            {
                yield return message;
            }
        }
    }
}
