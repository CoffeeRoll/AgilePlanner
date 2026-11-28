using System.Security.Claims;
using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Who may open a project's live stream, and for how long. The stream carries no data, but it
/// does tell its reader when things change, so it is held to the same read access as the
/// project itself, through the real access rules.
/// </summary>
public class ProjectEventsControllerTests : IDisposable
{
    private const long Private = 1, Public = 2;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly LiveNoticeHub _hub = new();

    public ProjectEventsControllerTests()
    {
        _db.Projects.AddRange(
            // IsPublic is said both ways: a new project is public unless told otherwise.
            new Project { Id = Private, Name = "Private", Key = "PR", CreatedByName = "tester", IsPublic = false },
            new Project { Id = Public, Name = "Public", Key = "PU", CreatedByName = "tester", IsPublic = true });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_member_gets_a_stream()
    {
        var result = await Controller(User("alice", member: Private)).Stream(Private);

        Assert.IsType<ServerSentEventsResult<string>>(result);
        Assert.Equal(1, _hub.Count);
    }

    [Fact]
    public async Task Anyone_who_can_read_a_public_project_gets_its_stream()
    {
        var result = await Controller(User("bob")).Stream(Public);

        Assert.IsType<ServerSentEventsResult<string>>(result);
    }

    [Fact]
    public async Task Someone_who_cannot_read_the_project_is_refused_and_holds_no_stream()
    {
        var result = await Controller(User("mallory")).Stream(Private);

        Assert.IsType<ForbidHttpResult>(result);
        Assert.Equal(0, _hub.Count);
    }

    [Fact]
    public async Task A_caller_the_app_does_not_know_is_refused()
    {
        var result = await Controller(new ClaimsPrincipal(new ClaimsIdentity())).Stream(Public);

        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task A_reader_holding_too_many_streams_is_told_to_slow_down()
    {
        var alice = User("alice", member: Private);
        for (var i = 0; i < LiveNoticeHub.StreamsPerUser; i++)
        {
            await Controller(alice).Stream(Private);
        }

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Controller(alice).Stream(Private));

        Assert.Equal(StatusCodes.Status429TooManyRequests, refused.Status);
    }

    [Fact]
    public void A_stream_lasts_until_the_token_expires()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        Assert.Equal(TimeSpan.FromMinutes(5), ProjectEventsController.Lifetime(Expiring(now.AddMinutes(5)), now));
    }

    [Fact]
    public void A_stream_lasts_no_longer_than_the_longest_allowed_however_long_the_token_lives()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        Assert.Equal(ProjectEventsController.LongestStream, ProjectEventsController.Lifetime(Expiring(now.AddHours(8)), now));
        Assert.Equal(ProjectEventsController.LongestStream, ProjectEventsController.Lifetime(new ClaimsPrincipal(new ClaimsIdentity()), now));
    }

    [Fact]
    public void A_token_about_to_expire_still_gets_a_moment_rather_than_none()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        Assert.Equal(TimeSpan.FromSeconds(1), ProjectEventsController.Lifetime(Expiring(now.AddSeconds(-30)), now));
    }

    private ProjectEventsController Controller(ClaimsPrincipal user)
    {
        var projects = new ProjectRepository(_db);
        var members = new ProjectMemberService(
            new MembershipRepository(_db),
            new UserRepository(_db),
            projects,
            new ProjectGraphCache(projects),
            NullLogger<ProjectMemberService>.Instance,
            TestMapper.Instance);
        return new ProjectEventsController(members, _hub)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } },
        };
    }

    private ClaimsPrincipal User(string username, long? member = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            IdentityProviderId = $"sub-{username}",
            Username = username,
            Email = $"{username}@example.com",
        };
        _db.Users.Add(user);
        if (member is long projectId)
        {
            _db.Set<ProjectMember>().Add(new ProjectMember { ProjectId = projectId, UserId = user.Id, Role = ProjectRole.Member });
        }
        _db.SaveChanges();
        return new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", user.IdentityProviderId), new Claim("preferred_username", user.Username)], "test"));
    }

    private static ClaimsPrincipal Expiring(DateTimeOffset at) =>
        new(new ClaimsIdentity([new Claim("exp", at.ToUnixTimeSeconds().ToString())], "test"));
}
