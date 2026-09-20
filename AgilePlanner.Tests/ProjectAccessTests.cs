using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// The project permission engine: who may read a project, who may change it, and who may
/// administer it.
/// </summary>
/// <remarks>
/// Every project-scoped endpoint in the API delegates its gate to one of these four methods, so
/// they are the whole of the authorization surface below the system-admin role. Nothing exercised
/// them. <c>UserProvisioningTests</c> covers the same class but only <c>ResolveUserIdAsync</c>, and
/// <c>PluginAuthorizerTests</c> asserts against a fake that states the answers rather than
/// computing them, above a comment reading "the real service's logic is exercised elsewhere". It
/// was not.
///
/// What makes that worth closing is the shape of the code rather than any suspicion about it. Read
/// access is a disjunction of four separate grants (membership, public, an ancestor program, a
/// program seen from below) and edit access is deliberately NOT any of them. A grant that leaked
/// from the first list into the second would still pass every test that only ever asks whether
/// someone can see a project.
/// </remarks>
public class ProjectAccessTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    // A worked topology. Read access has four independent sources, and each project below exists
    // to isolate exactly one of them.
    //
    //   Program (1) ------ Child (2) ------ Grandchild (3)      private, program-parented
    //   Plain (4) -------- PlainChild (5)                       private, NOT a program
    //   Private (6)                                             private, unrelated
    //   Public (7)                                              public, unrelated
    private const long Program = 1, Child = 2, Grandchild = 3;
    private const long Plain = 4, PlainChild = 5;
    private const long Private = 6, Public = 7;

    private ProjectMemberService NewService()
    {
        // A fresh graph cache per call. ProjectGraphCache memoizes the whole project table on
        // first read and is registered scoped, so one built before seeding would answer from an
        // empty graph for the rest of the test.
        var projects = new ProjectRepository(_db);
        return new ProjectMemberService(
            new MembershipRepository(_db),
            new UserRepository(_db),
            projects,
            new ProjectGraphCache(projects),
            NullLogger<ProjectMemberService>.Instance,
            TestMapper.Instance);
    }

    public ProjectAccessTests()
    {
        _db.Projects.AddRange(
            NewProject(Program, "Program", ProjectType.Program),
            NewProject(Child, "Child", parent: Program),
            NewProject(Grandchild, "Grandchild", parent: Child),
            NewProject(Plain, "Plain"),
            NewProject(PlainChild, "PlainChild", parent: Plain),
            NewProject(Private, "Private"),
            NewProject(Public, "Public", isPublic: true));
        _db.SaveChanges();
    }

    private static Project NewProject(
        long id,
        string name,
        ProjectType type = ProjectType.Kanban,
        long? parent = null,
        bool isPublic = false) =>
        new()
        {
            Id = id,
            Name = name,
            Key = name[..2].ToUpperInvariant(),
            Type = type,
            ParentProjectId = parent,
            IsPublic = isPublic,
            CreatedByName = "tester",
        };

    /// <summary>
    /// Creates an application user and, when a role is given, their membership of one project.
    /// Returns the principal a request from them would carry.
    /// </summary>
    private ClaimsPrincipal User(string username, long? projectId = null, ProjectRole role = ProjectRole.Member)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            IdentityProviderId = $"sub-{username}",
            Username = username,
            Email = $"{username}@example.com",
        };
        _db.Users.Add(user);
        if (projectId is long id)
        {
            _db.Set<ProjectMember>().Add(new ProjectMember { ProjectId = id, UserId = user.Id, Role = role });
        }
        _db.SaveChanges();
        return Principal(user);
    }

    private static ClaimsPrincipal Principal(User user) =>
        new(new ClaimsIdentity(
            [new Claim("sub", user.IdentityProviderId), new Claim("preferred_username", user.Username)],
            "test"));

    private Guid IdOf(ClaimsPrincipal principal) =>
        _db.Users.Single(u => u.IdentityProviderId == principal.FindFirst("sub")!.Value).Id;

    // ---- membership ----------------------------------------------------------------------

    [Fact]
    public async Task A_member_can_read_and_edit_but_not_administer()
    {
        var member = User("member", Private);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Private, member));
        Assert.True(await svc.CanEditAsync(Private, member));
        Assert.False(await svc.IsAdminAsync(Private, member));
    }

    [Fact]
    public async Task An_admin_can_do_all_three()
    {
        var admin = User("admin", Private, ProjectRole.Admin);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Private, admin));
        Assert.True(await svc.CanEditAsync(Private, admin));
        Assert.True(await svc.IsAdminAsync(Private, admin));
    }

    /// <summary>
    /// The role exists for auditors and stakeholders: full sight of the project, no ability to
    /// change any of it.
    /// </summary>
    [Fact]
    public async Task An_observer_reads_everything_and_writes_nothing()
    {
        var observer = User("observer", Private, ProjectRole.Observer);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Private, observer));
        Assert.False(await svc.CanEditAsync(Private, observer));
        Assert.False(await svc.IsAdminAsync(Private, observer));
    }

    [Fact]
    public async Task A_non_member_gets_nothing_on_a_private_project()
    {
        var stranger = User("stranger");
        var svc = NewService();

        Assert.False(await svc.CanAccessAsync(Private, stranger));
        Assert.False(await svc.CanEditAsync(Private, stranger));
        Assert.False(await svc.IsAdminAsync(Private, stranger));
    }

    /// <summary>
    /// Membership is per project, not a rank that travels.
    /// </summary>
    [Fact]
    public async Task Membership_of_one_project_grants_nothing_on_another()
    {
        var elsewhere = User("elsewhere", Plain, ProjectRole.Admin);
        var svc = NewService();

        Assert.False(await svc.CanAccessAsync(Private, elsewhere));
        Assert.False(await svc.IsAdminAsync(Private, elsewhere));
    }

    [Fact]
    public async Task An_anonymous_request_is_refused_everywhere()
    {
        var svc = NewService();

        // Even the public project: "public" means every signed-in user, not the internet.
        Assert.False(await svc.CanAccessAsync(Public, (ClaimsPrincipal?)null));
        Assert.False(await svc.CanAccessAsync(Private, (ClaimsPrincipal?)null));
        Assert.False(await svc.CanEditAsync(Private, (ClaimsPrincipal?)null));
        Assert.False(await svc.IsAdminAsync(Private, (ClaimsPrincipal?)null));
        Assert.False(await svc.CanPlanViaProgramAsync(Child, (ClaimsPrincipal?)null));
    }

    // ---- public projects -----------------------------------------------------------------

    /// <summary>
    /// The one grant that reaches someone with no membership at all, which is why it must stop
    /// dead at read.
    /// </summary>
    [Fact]
    public async Task A_public_project_is_readable_by_any_signed_in_user_and_writable_by_none()
    {
        var stranger = User("stranger");
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Public, stranger));
        Assert.False(await svc.CanEditAsync(Public, stranger));
        Assert.False(await svc.IsAdminAsync(Public, stranger));
    }

    /// <summary>
    /// Project.IsPublic defaults to TRUE, so a project created without a decision about
    /// visibility is readable by everyone with an account. That is the intended default, and it
    /// is the sort of default worth failing loudly if it is ever flipped by accident.
    /// </summary>
    [Fact]
    public async Task A_project_created_without_a_visibility_decision_is_public()
    {
        _db.Projects.Add(new Project { Id = 99, Name = "Defaults", Key = "DF", CreatedByName = "tester" });
        _db.SaveChanges();
        var stranger = User("stranger");

        Assert.True(await NewService().CanAccessAsync(99, stranger));
    }

    // ---- program hierarchy ---------------------------------------------------------------

    /// <summary>
    /// Program membership sees the whole subtree, at any depth.
    /// </summary>
    [Fact]
    public async Task A_program_member_can_read_every_project_beneath_it()
    {
        var lead = User("lead", Program);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Child, lead));
        Assert.True(await svc.CanAccessAsync(Grandchild, lead));
    }

    /// <summary>
    /// The rule the whole hierarchy design rests on. Seeing a project through a program never
    /// carries the right to change it.
    /// </summary>
    [Fact]
    public async Task A_program_member_cannot_edit_or_administer_the_projects_it_can_see()
    {
        var lead = User("lead", Program, ProjectRole.Admin);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Child, lead));
        Assert.False(await svc.CanEditAsync(Child, lead));
        Assert.False(await svc.IsAdminAsync(Child, lead));
    }

    /// <summary>
    /// Ordinary parentage is not a program. Only a Program ancestor extends access downward, so a
    /// nested project cannot be used as a back door into its parent's neighbours.
    /// </summary>
    [Fact]
    public async Task A_plain_parent_project_does_not_extend_access_to_its_children()
    {
        var member = User("member", Plain);

        Assert.False(await NewService().CanAccessAsync(PlainChild, member));
    }

    /// <summary>
    /// The grant in the other direction: members of any project under a program may read the
    /// PROGRAM, because they have to see its plan to parent their epics to it.
    /// </summary>
    [Fact]
    public async Task A_member_of_a_project_under_a_program_can_read_the_program()
    {
        var member = User("member", Grandchild);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Program, member));
        Assert.False(await svc.CanEditAsync(Program, member));
    }

    /// <summary>
    /// That upward grant is specific to programs, and must not become a general "read your
    /// ancestors" rule.
    /// </summary>
    [Fact]
    public async Task A_member_of_a_child_project_cannot_read_a_plain_parent()
    {
        var member = User("member", PlainChild);

        Assert.False(await NewService().CanAccessAsync(Plain, member));
    }

    /// <summary>
    /// Reading a program does not make its other projects visible: the grant is to the program
    /// itself, not sideways across the portfolio.
    /// </summary>
    [Fact]
    public async Task Reading_a_program_from_below_does_not_expose_its_other_projects()
    {
        _db.Projects.Add(NewProject(8, "Sibling", parent: Program));
        _db.SaveChanges();
        var member = User("member", Grandchild);
        var svc = NewService();

        Assert.True(await svc.CanAccessAsync(Program, member));
        Assert.False(await svc.CanAccessAsync(8, member));
    }

    // ---- program planning rights ---------------------------------------------------------

    /// <summary>
    /// The single narrow write that hierarchy does confer: an editing member of an ancestor
    /// program may schedule epic-level work in the projects beneath it.
    /// </summary>
    [Fact]
    public async Task An_editing_program_member_may_plan_into_the_subtree()
    {
        var lead = User("lead", Program);
        var svc = NewService();

        Assert.True(await svc.CanPlanViaProgramAsync(Child, lead));
        Assert.True(await svc.CanPlanViaProgramAsync(Grandchild, lead));
    }

    [Fact]
    public async Task An_observer_on_the_program_may_not_plan()
    {
        var watcher = User("watcher", Program, ProjectRole.Observer);

        Assert.False(await NewService().CanPlanViaProgramAsync(Child, watcher));
    }

    /// <summary>
    /// Planning rights come from the program above, never from the project itself. A member of
    /// the child holds ordinary edit rights there and no program rights at all.
    /// </summary>
    [Fact]
    public async Task Membership_of_the_project_itself_is_not_program_planning_rights()
    {
        var member = User("member", Child);
        var svc = NewService();

        Assert.True(await svc.CanEditAsync(Child, member));
        Assert.False(await svc.CanPlanViaProgramAsync(Child, member));
    }

    [Fact]
    public async Task A_plain_parent_confers_no_planning_rights()
    {
        var member = User("member", Plain);

        Assert.False(await NewService().CanPlanViaProgramAsync(PlainChild, member));
    }

    // ---- the accessible-project listing --------------------------------------------------

    /// <summary>
    /// Backs the project list. It has to agree with <c>CanAccessAsync</c> on the membership and
    /// program-subtree grants, or the list shows projects that then refuse to open.
    /// </summary>
    [Fact]
    public async Task Accessible_ids_expand_a_program_membership_to_its_subtree()
    {
        var lead = User("lead", Program);

        var ids = await NewService().AccessibleProjectIdsAsync(IdOf(lead));

        Assert.Equal([Program, Child, Grandchild], ids.Order());
    }

    [Fact]
    public async Task Accessible_ids_for_an_ordinary_member_are_just_their_own_projects()
    {
        var member = User("member", Child);

        var ids = await NewService().AccessibleProjectIdsAsync(IdOf(member));

        Assert.Equal([Child], ids);
    }

    [Fact]
    public async Task Accessible_ids_are_empty_for_someone_with_no_memberships()
    {
        var stranger = User("stranger");

        Assert.Empty(await NewService().AccessibleProjectIdsAsync(IdOf(stranger)));
    }

    // ---- keeping an administrator ---------------------------------------------------------

    /// <summary>
    /// A project with no admin cannot be administered by anyone: nobody can add members, restore
    /// a role, or configure a board, and there is no route back from inside the product. Both
    /// paths out of the role are therefore blocked while an admin is the last one.
    /// </summary>
    [Fact]
    public async Task The_last_admin_cannot_be_demoted()
    {
        var admin = User("admin", Private, ProjectRole.Admin);
        var svc = NewService();

        Assert.False(await svc.UpdateRoleAsync(Private, IdOf(admin), (int)ProjectRole.Member));
        Assert.Equal(ProjectRole.Admin, await svc.GetRoleAsync(Private, IdOf(admin)));
    }

    [Fact]
    public async Task The_last_admin_cannot_be_removed()
    {
        var admin = User("admin", Private, ProjectRole.Admin);
        var svc = NewService();

        Assert.False(await svc.RemoveAsync(Private, IdOf(admin)));
        Assert.Equal(ProjectRole.Admin, await svc.GetRoleAsync(Private, IdOf(admin)));
    }

    [Fact]
    public async Task An_admin_can_be_demoted_once_a_second_one_exists()
    {
        var first = User("first", Private, ProjectRole.Admin);
        User("second", Private, ProjectRole.Admin);
        var svc = NewService();

        Assert.True(await svc.UpdateRoleAsync(Private, IdOf(first), (int)ProjectRole.Observer));
        Assert.Equal(ProjectRole.Observer, await svc.GetRoleAsync(Private, IdOf(first)));
    }

    [Fact]
    public async Task An_admin_can_be_removed_once_a_second_one_exists()
    {
        var first = User("first", Private, ProjectRole.Admin);
        User("second", Private, ProjectRole.Admin);
        var svc = NewService();

        Assert.True(await svc.RemoveAsync(Private, IdOf(first)));
        Assert.Null(await svc.GetRoleAsync(Private, IdOf(first)));
    }

    /// <summary>
    /// The rule guards the ROLE, not the person: an ordinary member may always be removed, and
    /// the last admin of one project is not protected in another.
    /// </summary>
    [Fact]
    public async Task A_non_admin_member_can_always_be_removed()
    {
        User("admin", Private, ProjectRole.Admin);
        var member = User("member", Private);
        var svc = NewService();

        Assert.True(await svc.RemoveAsync(Private, IdOf(member)));
        Assert.Null(await svc.GetRoleAsync(Private, IdOf(member)));
    }

    [Fact]
    public async Task Removing_someone_who_is_not_a_member_reports_failure()
    {
        var stranger = User("stranger");

        Assert.False(await NewService().RemoveAsync(Private, IdOf(stranger)));
    }
}
