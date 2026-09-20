using AgilePlanner.ApiService.Services.Interfaces;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The access checks, for the case where the project is not known to exist.
/// </summary>
/// <remarks>
/// Controllers usually reach a project indirectly: a card id, a board id, a resource ref. That
/// resolution returns <c>long?</c>, and null means the thing was not found - which must deny,
/// because "no such board" is not something to tell a caller who has no rights to the board's
/// project in the first place.
/// <para>
/// Seventeen call sites wrote that out as
/// <c>projectId is null || !await members.CanAccessAsync(projectId.Value, User)</c>
/// (Specs/CodeQualityReview.md C4). The check itself is fine and stays visible in the action; what
/// repeated was the null guard and the <c>.Value</c> beside it, and that half is the half with a
/// failure mode. Forgetting it does not fail to compile and does not fail a test - <c>.Value</c>
/// on a null throws, turning a 403 into a 500, and any rewrite that quiets the compiler with
/// <c>!</c> turns it into an unchecked call with a garbage id.
/// </para>
/// <para>
/// Extension methods rather than interface members on purpose. Null-handling is a convenience for
/// the caller, not a responsibility of the service, and putting it here means no implementation -
/// including a test double - can get the null case wrong, because there is only one of it.
/// </para>
/// <para>
/// These do not shadow the existing <c>long</c> overloads: C# prefers an instance method to an
/// extension method, so a call with a plain <c>long</c> still binds to the service itself.
/// </para>
/// </remarks>
public static class ProjectAccessExtensions
{
    /// <summary>Read access, denying when the project could not be resolved.</summary>
    public static async Task<bool> CanAccessAsync(
        this IProjectMemberService members, long? projectId, ClaimsPrincipal? principal)
        => projectId is not null && await members.CanAccessAsync(projectId.Value, principal);

    /// <summary>Write access, denying when the project could not be resolved.</summary>
    public static async Task<bool> CanEditAsync(
        this IProjectMemberService members, long? projectId, ClaimsPrincipal? principal)
        => projectId is not null && await members.CanEditAsync(projectId.Value, principal);

    /// <summary>Project administration, denying when the project could not be resolved.</summary>
    public static async Task<bool> IsAdminAsync(
        this IProjectMemberService members, long? projectId, ClaimsPrincipal? principal)
        => projectId is not null && await members.IsAdminAsync(projectId.Value, principal);

    /// <summary>
    /// The project a board belongs to, or null when there is no such board.
    /// </summary>
    /// <remarks>
    /// Columns and swimlanes are addressed by board, not by project, so both controllers have to
    /// resolve one before they can check anything - and both had defined this privately and
    /// identically (Specs/CodeQualityReview.md C4). It lives here beside the checks it feeds
    /// because the null it returns is the null those checks deny on, and the two halves are only
    /// correct together.
    /// </remarks>
    public static async Task<long?> ProjectIdForBoardAsync(this IBoardService boards, long boardId)
        => (await boards.GetDtoAsync(boardId))?.ProjectId;
}
