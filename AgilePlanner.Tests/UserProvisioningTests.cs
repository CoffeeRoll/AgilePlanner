using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// Resolving a signed-in principal to an application profile, including creating one the first
/// time somebody signs in.
/// </summary>
/// <remarks>
/// The gap these close: Keycloak is the user directory, but the app keeps its own Users row
/// joined by the identity provider's subject, and nothing created that row outside the
/// installer's seeding. A person added in Keycloak could authenticate and then not exist - no
/// profile, absent from every picker, 404 from "users/me" - with no way to fix it from inside
/// the product.
/// </remarks>
public class UserProvisioningTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private ProjectMemberService NewService() => new(
        new MembershipRepository(_db),
        new UserRepository(_db),
        new ProjectRepository(_db),
        new ProjectGraphCache(new ProjectRepository(_db)),
        NullLogger<ProjectMemberService>.Instance,
        TestMapper.Instance);

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));

    private static ClaimsPrincipal RealmUser(
        string sub, string username = "jane", string email = "jane@example.com") =>
        Principal(
            ("sub", sub),
            ("preferred_username", username),
            ("email", email),
            ("given_name", "Jane"),
            ("family_name", "Doe"));

    [Fact]
    public async Task First_sign_in_creates_the_profile_from_the_token()
    {
        var id = await NewService().ResolveUserIdAsync(RealmUser("kc-sub-1"));

        Assert.NotNull(id);
        var user = _db.Users.Single();
        Assert.Equal("kc-sub-1", user.IdentityProviderId);
        Assert.Equal("jane", user.Username);
        Assert.Equal("jane@example.com", user.Email);
        Assert.Equal("Jane", user.FirstName);
        Assert.Equal("Doe", user.LastName);
    }

    /// <summary>
    /// Provisioning is identity only - it must not hand out any access.
    /// </summary>
    [Fact]
    public async Task A_provisioned_user_gets_no_memberships_and_no_creator_rights()
    {
        await NewService().ResolveUserIdAsync(RealmUser("kc-sub-2"));

        var user = _db.Users.Single();
        Assert.False(user.IsProjectCreator);
        Assert.False(user.IsProgramCreator);
        Assert.Empty(_db.Set<ProjectMember>().Where(m => m.UserId == user.Id));
    }

    [Fact]
    public async Task Signing_in_again_reuses_the_same_profile()
    {
        var service = NewService();
        var first = await service.ResolveUserIdAsync(RealmUser("kc-sub-3"));
        var second = await service.ResolveUserIdAsync(RealmUser("kc-sub-3"));

        Assert.Equal(first, second);
        Assert.Single(_db.Users);
    }

    /// <summary>
    /// A rename in Keycloak must follow the subject, not create a second person.
    /// </summary>
    [Fact]
    public async Task A_renamed_user_keeps_their_profile()
    {
        var service = NewService();
        var first = await service.ResolveUserIdAsync(RealmUser("kc-sub-4", "jane"));
        var second = await service.ResolveUserIdAsync(RealmUser("kc-sub-4", "jane.doe"));

        Assert.Equal(first, second);
        Assert.Single(_db.Users);
    }

    /// <summary>
    /// The installer seeds the administrator with a subject already attached, so the normal
    /// lookup finds them and nothing is created.
    /// </summary>
    [Fact]
    public async Task An_existing_profile_is_matched_rather_than_duplicated()
    {
        var seeded = new User
        {
            Id = Guid.NewGuid(),
            IdentityProviderId = "kc-sub-5",
            Username = "admin",
            Email = "admin@example.com",
        };
        _db.Users.Add(seeded);
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var id = await NewService().ResolveUserIdAsync(RealmUser("kc-sub-5", "admin", "admin@example.com"));

        Assert.Equal(seeded.Id, id);
        Assert.Single(_db.Users);
    }

    /// <summary>
    /// A profile that predates having a subject - imported by hand, say - is claimed by the
    /// person it belongs to rather than duplicated alongside them.
    /// </summary>
    [Fact]
    public async Task A_profile_without_a_subject_adopts_the_one_that_signs_in()
    {
        var imported = new User
        {
            Id = Guid.NewGuid(),
            IdentityProviderId = "",
            Username = "jane",
            Email = "jane@example.com",
        };
        _db.Users.Add(imported);
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var id = await NewService().ResolveUserIdAsync(RealmUser("kc-sub-6", "jane"));

        Assert.Equal(imported.Id, id);
        Assert.Single(_db.Users);
        Assert.Equal("kc-sub-6", _db.Users.Single().IdentityProviderId);
    }

    /// <summary>
    /// Email is the one claim with no substitute - it is a required column and the fallback for
    /// a missing username. Without it, resolve to nothing rather than persist a placeholder
    /// identity that would later have to be untangled from a real one.
    /// </summary>
    [Fact]
    public async Task A_token_without_an_email_provisions_nothing()
    {
        var id = await NewService().ResolveUserIdAsync(
            Principal(("sub", "kc-sub-7"), ("preferred_username", "jane")));

        Assert.Null(id);
        Assert.Empty(_db.Users);
    }

    /// <summary>
    /// A username is expected (Keycloak's profile scope always carries preferred_username) but
    /// not essential: the email stands in, so an unusual identity provider still yields a
    /// working profile instead of a 404 nobody can clear.
    /// </summary>
    [Fact]
    public async Task A_token_without_a_username_falls_back_to_the_email()
    {
        var id = await NewService().ResolveUserIdAsync(
            Principal(("sub", "kc-sub-8"), ("email", "jane@example.com")));

        Assert.NotNull(id);
        Assert.Equal("jane@example.com", _db.Users.Single().Username);
    }

    /// <summary>
    /// An anonymous or subject-less principal is nobody, and creates nobody.
    /// </summary>
    [Fact]
    public async Task A_principal_without_a_subject_provisions_nothing()
    {
        var service = NewService();

        Assert.Null(await service.ResolveUserIdAsync(null));
        Assert.Null(await service.ResolveUserIdAsync(Principal(("email", "nobody@example.com"))));
        Assert.Empty(_db.Users);
    }
}
