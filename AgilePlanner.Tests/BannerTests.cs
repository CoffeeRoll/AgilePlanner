using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// System banners (AP-24), and the two things about them that are easy to get quietly wrong.
/// </summary>
/// <remarks>
/// A banner is the one piece of administrator-authored content that renders on EVERY page for
/// EVERY user, and it carries two attacker-shaped fields: a colour that lands inside a style
/// attribute and a link that lands inside an href. Structured segments exist so there is no
/// document to escape from, but that only holds while the values themselves are checked, so most
/// of what follows feeds the validator things it must refuse.
///
/// The second is ordering, which stopped being something a client sends and became something the
/// server owns: position is assigned on create and changed only by reordering, so saving a banner
/// can never move it.
///
/// Dismissal is deliberately absent. It is per-browser reading state (see banners.test.ts), and
/// the only part the server knows is whether a banner offers it at all.
/// </remarks>
public class BannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BannerService NewService(string name) => NewServiceWithDb(name).Service;

    /// <summary>
    /// The service and the context behind it, for tests that have to seed the projects a
    /// project-scoped banner refers to.
    /// </summary>
    private static (BannerService Service, ApplicationDbContext Db) NewServiceWithDb(string name)
    {
        var context = InMemoryDb.NewContext(name);
        var service = new BannerService(
            new BannerRepository(context),
            NullLogger<BannerService>.Instance,
            TestMapper.Instance);
        return (service, context);
    }

    /// <summary>Adds a project so a banner can be scoped to it, and returns its id.</summary>
    private static async Task<long> SeedProjectAsync(ApplicationDbContext db, string key)
    {
        var project = new Project { Name = key, Key = key, CreatedByName = "admin" };
        db.Projects.Add(project);
        await db.SaveChangesAsync(Ct);
        return project.Id;
    }

    private static SaveBannerDto Save(params BannerSegmentDto[] segments) => new()
    {
        Segments = segments.ToList(),
    };

    private static BannerSegmentDto Segment(string text = "Scheduled maintenance", string? color = null,
        string? href = null) => new() { Text = text, Color = color, Href = href };

    // ---------------------------------------------------------------- links

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:alert(1)")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("//evil.example.com/path")]
    [InlineData("evil.example.com")]
    public async Task RefusesALinkThatIsNotHttpOrAnAppPath(string href)
    {
        // The protocol-relative case is the one most likely to slip through a hand-written check:
        // it starts with a slash, reads like a path, and navigates to somebody else's origin.
        var svc = NewService(nameof(RefusesALinkThatIsNotHttpOrAnAppPath) + href);

        var (banner, error) = await svc.CreateAsync(null, Save(Segment(href: href)), "admin");

        Assert.Null(banner);
        Assert.Equal("banners.unsafeLink", error?.Code);
    }

    [Theory]
    [InlineData("https://example.com/status")]
    [InlineData("http://example.com/status")]
    [InlineData("/projects/1/board")]
    public async Task AcceptsHttpLinksAndPathsWithinTheApp(string href)
    {
        var svc = NewService(nameof(AcceptsHttpLinksAndPathsWithinTheApp) + href);

        var (banner, error) = await svc.CreateAsync(null, Save(Segment(href: href)), "admin");

        Assert.Null(error);
        Assert.NotNull(banner);
        Assert.Equal(href, banner!.Segments[0].Href);
    }

    // --------------------------------------------------------------- colours

    [Theory]
    [InlineData("red")]
    [InlineData("#ff")]
    [InlineData("#gggggg")]
    [InlineData("#fff; background-image: url(https://evil.example.com/x)")]
    [InlineData("rgb(255,0,0)")]
    public async Task RefusesAColourThatIsNotAPlainHexValue(string color)
    {
        // The fourth case is the reason this is an exact-match regex rather than a "starts with #"
        // check: it is a valid-looking colour that carries a second declaration out with it.
        var svc = NewService(nameof(RefusesAColourThatIsNotAPlainHexValue) + color);

        var (banner, error) = await svc.CreateAsync(null, Save(Segment(color: color)), "admin");

        Assert.Null(banner);
        Assert.Equal("banners.segmentColor", error?.Code);
        Assert.Equal(color, error!.Args["color"]);
    }

    [Theory]
    [InlineData("#c62828")]
    [InlineData("#FFF")]
    public async Task AcceptsShortAndLongHexColours(string color)
    {
        var svc = NewService(nameof(AcceptsShortAndLongHexColours) + color);

        var (banner, error) = await svc.CreateAsync(null, Save(Segment(color: color)), "admin");

        Assert.Null(error);
        Assert.Equal(color, banner!.Segments[0].Color);
    }

    [Fact]
    public async Task RefusesABackgroundColourThatIsNotHex()
    {
        var svc = NewService(nameof(RefusesABackgroundColourThatIsNotHex));

        var dto = Save(Segment());
        dto.BackgroundColor = "url(javascript:alert(1))";
        var (banner, error) = await svc.CreateAsync(null, dto, "admin");

        Assert.Null(banner);
        Assert.Equal("banners.backgroundColor", error?.Code);
    }

    // -------------------------------------------------------------- segments

    [Fact]
    public async Task DropsEmptySegmentsButKeepsWhitespaceOnesAsSeparators()
    {
        // The distinction the whole spacing behaviour rests on. An untouched row is EMPTY and
        // disappears; a row holding a space is a SEPARATOR somebody typed on purpose, and
        // dropping it is what ran every segment together.
        var svc = NewService(nameof(DropsEmptySegmentsButKeepsWhitespaceOnesAsSeparators));

        var (kept, keptError) = await svc.CreateAsync(null, 
            Save(Segment("Real text"), Segment(" "), Segment("")), "admin");
        Assert.Null(keptError);
        Assert.Equal(["Real text", " "], kept!.Segments.Select(s => s.Text));
    }

    [Fact]
    public async Task RefusesABannerThatIsNothingButSpaces()
    {
        // A coloured strip with nothing readable in it is not a notice, and nobody looking at it
        // could say what it was for.
        var svc = NewService(nameof(RefusesABannerThatIsNothingButSpaces));

        var (banner, error) = await svc.CreateAsync(null, Save(Segment("  "), Segment("")), "admin");

        Assert.Null(banner);
        Assert.Equal("banners.noText", error?.Code);
    }

    [Fact]
    public async Task RefusesMoreSegmentsThanCanBeRendered()
    {
        var svc = NewService(nameof(RefusesMoreSegmentsThanCanBeRendered));

        var many = Enumerable.Range(0, 51).Select(i => Segment($"part {i}")).ToArray();
        var (banner, error) = await svc.CreateAsync(null, Save(many), "admin");

        Assert.Null(banner);
        Assert.Equal("banners.tooManySegments", error?.Code);
        Assert.Equal(50, error!.Args["count"]);
    }

    [Fact]
    public async Task RefusesASegmentLongerThanANotice()
    {
        var svc = NewService(nameof(RefusesASegmentLongerThanANotice));

        var (banner, error) = await svc.CreateAsync(null, Save(Segment(new string('x', 501))), "admin");

        Assert.Null(banner);
        Assert.Equal("banners.segmentTooLong", error?.Code);
        Assert.Equal(500, error!.Args["count"]);
    }

    [Fact]
    public async Task KeepsTheSpacesAnAuthorTypedAroundASegment()
    {
        // Segments are separate fields, so the gap between two of them can only be typed at the
        // end of one or the start of the next. Trimming here is what crushed them together.
        var svc = NewService(nameof(KeepsTheSpacesAnAuthorTypedAroundASegment));

        var (banner, _) = await svc.CreateAsync(null, Save(Segment("Maintenance "), Segment("Saturday")), "admin");

        Assert.Equal(["Maintenance ", "Saturday"], banner!.Segments.Select(s => s.Text));
    }

    // ------------------------------------------------------------- dismissal

    [Fact]
    public void IsNotDismissibleUnlessTheAuthorSaysSo()
    {
        // The default is the whole safety property: a banner that arrives without the field set
        // is one no reader is offered a way to hide.
        //
        // This flag is ALL the server knows about dismissal. Whether a given reader has hidden a
        // banner lives in their own browser, keyed by the banner's UpdatedAt, so an edited banner
        // reappears with nothing here to clear. That behaviour is covered by banners.test.ts.
        Assert.False(new SaveBannerDto { Segments = [] }.IsDismissible);
        Assert.False(new Banner().IsDismissible);
    }

    // ------------------------------------------------------------ visibility

    [Fact]
    public async Task InactiveBannersAreNotShownButAreStillListedForAdministrators()
    {
        // Off hides without deleting, which is how a recurring notice survives between the weeks
        // it applies to. The admin list has to keep showing it or it would look deleted.
        var svc = NewService(nameof(InactiveBannersAreNotShownButAreStillListedForAdministrators));
        var dto = Save(Segment("Out of season"));
        dto.IsActive = false;
        await svc.CreateAsync(null, dto, "admin");

        Assert.Empty(await svc.GetVisibleAsync(null));
        Assert.Single(await svc.GetInScopeAsync(null));
    }

    [Fact]
    public async Task AnUnresolvedUserStillSeesTheActiveBanners()
    {
        // Somebody whose profile has not been provisioned yet has no dismissals, and showing them
        // nothing would hide exactly the notices a new arrival most needs.
        var svc = NewService(nameof(AnUnresolvedUserStillSeesTheActiveBanners));
        await svc.CreateAsync(null, Save(Segment()), "admin");

        Assert.Single(await svc.GetVisibleAsync(null));
    }

    [Fact]
    public async Task NewBannersAppendToTheEndOfTheStrip()
    {
        // A new banner has no position until somebody drags it, and the only answer that does not
        // surprise anyone is "after the ones already there".
        var svc = NewService(nameof(NewBannersAppendToTheEndOfTheStrip));
        await svc.CreateAsync(null, Save(Segment("first")), "admin");
        await svc.CreateAsync(null, Save(Segment("second")), "admin");
        await svc.CreateAsync(null, Save(Segment("third")), "admin");

        var ordered = await svc.GetVisibleAsync(null);

        Assert.Equal(["first", "second", "third"], ordered.Select(b => b.Segments[0].Text));
    }

    [Fact]
    public void AnOrderNamesEachBannerOnce()
    {
        // Checked by both scopes' controllers before the service runs, so it is tested here
        // directly rather than through either of them.
        Assert.Equal("banners.emptyOrder", BannerOrder.Validate(new ReorderBannersDto { Ids = [] })?.Code);
        Assert.Equal("banners.repeatedInOrder", BannerOrder.Validate(new ReorderBannersDto { Ids = [3, 1, 3] })?.Code);
        Assert.Null(BannerOrder.Validate(new ReorderBannersDto { Ids = [3, 1, 2] }));
    }

    [Fact]
    public async Task ReorderingSetsTheOrderFromTheIdsGiven()
    {
        var svc = NewService(nameof(ReorderingSetsTheOrderFromTheIdsGiven));
        var (a, _) = await svc.CreateAsync(null, Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(null, Save(Segment("b")), "admin");
        var (c, _) = await svc.CreateAsync(null, Save(Segment("c")), "admin");

        await svc.ReorderAsync(null, [c!.Id, a!.Id, b!.Id]);

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["c", "a", "b"], ordered.Select(x => x.Segments[0].Text));
    }

    [Fact]
    public async Task EditingABannerDoesNotMoveIt()
    {
        // The reason position left the save shape. While the editor carried a sort order, saving
        // sent whatever it defaulted to, so fixing a typo silently moved the banner.
        var svc = NewService(nameof(EditingABannerDoesNotMoveIt));
        var (a, _) = await svc.CreateAsync(null, Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(null, Save(Segment("b")), "admin");
        await svc.ReorderAsync(null, [b!.Id, a!.Id]);

        await svc.UpdateAsync(null, a.Id, Save(Segment("a, corrected")), "admin");

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["b", "a, corrected"], ordered.Select(x => x.Segments[0].Text));
    }

    [Fact]
    public async Task ReorderingLeavesBannersTheCallerDidNotMentionAfterTheOnesItDid()
    {
        // A client one banner out of date - somebody else added one while a drag was in flight -
        // must not delete it from the ordering or collapse it to the front.
        var svc = NewService(nameof(ReorderingLeavesBannersTheCallerDidNotMentionAfterTheOnesItDid));
        var (a, _) = await svc.CreateAsync(null, Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(null, Save(Segment("b")), "admin");
        var (unknown, _) = await svc.CreateAsync(null, Save(Segment("added meanwhile")), "admin");

        await svc.ReorderAsync(null, [b!.Id, a!.Id]);

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["b", "a", "added meanwhile"], ordered.Select(x => x.Segments[0].Text));
        Assert.Contains(ordered, x => x.Id == unknown!.Id);
    }

    // ----------------------------------------------------------------- scope

    [Fact]
    public async Task ThePlainAdminListShowsOnlyInstanceWideBanners()
    {
        // A system settings page listing every project's notices would be a different feature,
        // and a reorder there would renumber banners belonging to projects.
        var (svc, db) = NewServiceWithDb(nameof(ThePlainAdminListShowsOnlyInstanceWideBanners));
        var project = await SeedProjectAsync(db, "AP");
        await svc.CreateAsync(null, Save(Segment("system")), "admin");
        await svc.CreateAsync(project, Save(Segment("project")), "admin");

        var system = await svc.GetInScopeAsync(null);
        var scoped = await svc.GetInScopeAsync(project);

        Assert.Equal(["system"], system.Select(b => b.Segments[0].Text));
        Assert.Equal(["project"], scoped.Select(b => b.Segments[0].Text));
    }

    [Fact]
    public async Task AProjectsBannersAppearOnlyWhileThatProjectIsInView()
    {
        // The rule the scoping exists for. Somebody in several projects should not accumulate a
        // strip of everybody's announcements, and the dashboard - where no project is in view -
        // shows the instance-wide ones alone.
        var (svc, db) = NewServiceWithDb(nameof(AProjectsBannersAppearOnlyWhileThatProjectIsInView));
        var mine = await SeedProjectAsync(db, "AP");
        var theirs = await SeedProjectAsync(db, "OTHER");
        await svc.CreateAsync(null, Save(Segment("system")), "admin");
        await svc.CreateAsync(mine, Save(Segment("mine")), "admin");
        await svc.CreateAsync(theirs, Save(Segment("theirs")), "admin");

        Assert.Equal(["system"], (await svc.GetVisibleAsync(null)).Select(b => b.Segments[0].Text));
        Assert.Equal(["system", "mine"], (await svc.GetVisibleAsync(mine)).Select(b => b.Segments[0].Text));
        Assert.Equal(["system", "theirs"], (await svc.GetVisibleAsync(theirs)).Select(b => b.Segments[0].Text));
    }

    [Fact]
    public async Task InstanceWideBannersComeFirstWhateverTheirPositions()
    {
        // They concern the whole deployment, so a project notice must not push one below the fold.
        // The project banner is created first and given position 0 in its own scope, so ordering
        // by SortOrder alone would put it on top.
        var (svc, db) = NewServiceWithDb(nameof(InstanceWideBannersComeFirstWhateverTheirPositions));
        var project = await SeedProjectAsync(db, "AP");
        await svc.CreateAsync(project, Save(Segment("project")), "admin");
        await svc.CreateAsync(null, Save(Segment("system")), "admin");

        var shown = await svc.GetVisibleAsync(project);

        Assert.Equal(["system", "project"], shown.Select(b => b.Segments[0].Text));
    }

    [Fact]
    public async Task AProjectBannerCarriesItsProjectKeyForTheMarker()
    {
        // So the strip can say which project a notice belongs to without a second request.
        var (svc, db) = NewServiceWithDb(nameof(AProjectBannerCarriesItsProjectKeyForTheMarker));
        var project = await SeedProjectAsync(db, "AP");
        await svc.CreateAsync(project, Save(Segment("project")), "admin");
        await svc.CreateAsync(null, Save(Segment("system")), "admin");

        var shown = await svc.GetVisibleAsync(project);

        Assert.Null(shown.Single(b => b.ProjectId is null).ProjectKey);
        Assert.Equal("AP", shown.Single(b => b.ProjectId == project).ProjectKey);
    }

    [Fact]
    public async Task EditingRefusesABannerFromAnotherScope()
    {
        // THE AUTHORIZATION GUARD. A project admin is authorized for a SCOPE, not for a banner id,
        // so reaching their own route with a system banner's id - or another project's - has to be
        // refused. It answers "not found" because from inside that scope it genuinely is not
        // there, and the alternative confirms which ids exist elsewhere.
        var (svc, db) = NewServiceWithDb(nameof(EditingRefusesABannerFromAnotherScope));
        var mine = await SeedProjectAsync(db, "AP");
        var theirs = await SeedProjectAsync(db, "OTHER");
        var (system, _) = await svc.CreateAsync(null, Save(Segment("system")), "admin");
        var (other, _) = await svc.CreateAsync(theirs, Save(Segment("theirs")), "admin");

        var (_, _, systemNotFound) = await svc.UpdateAsync(mine, system!.Id, Save(Segment("hijacked")), "attacker");
        var (_, _, otherNotFound) = await svc.UpdateAsync(mine, other!.Id, Save(Segment("hijacked")), "attacker");

        Assert.True(systemNotFound);
        Assert.True(otherNotFound);
        // And the originals are untouched.
        Assert.Equal("system", (await svc.GetInScopeAsync(null)).Single().Segments[0].Text);
        Assert.Equal("theirs", (await svc.GetInScopeAsync(theirs)).Single().Segments[0].Text);
    }

    [Fact]
    public async Task DeletingRefusesABannerFromAnotherScope()
    {
        var (svc, db) = NewServiceWithDb(nameof(DeletingRefusesABannerFromAnotherScope));
        var mine = await SeedProjectAsync(db, "AP");
        var (system, _) = await svc.CreateAsync(null, Save(Segment("system")), "admin");

        Assert.False(await svc.DeleteAsync(mine, system!.Id));
        Assert.Single(await svc.GetInScopeAsync(null));
    }

    [Fact]
    public async Task ReorderingOneScopeLeavesTheOtherAlone()
    {
        // Without the scope filter, a project admin dragging their own banners would renumber the
        // system ones and push ids they cannot even see to the end of a list they never sent.
        var (svc, db) = NewServiceWithDb(nameof(ReorderingOneScopeLeavesTheOtherAlone));
        var project = await SeedProjectAsync(db, "AP");
        var (s1, _) = await svc.CreateAsync(null, Save(Segment("s1")), "admin");
        var (s2, _) = await svc.CreateAsync(null, Save(Segment("s2")), "admin");
        var (p1, _) = await svc.CreateAsync(project, Save(Segment("p1")), "admin");
        var (p2, _) = await svc.CreateAsync(project, Save(Segment("p2")), "admin");

        await svc.ReorderAsync(project, [p2!.Id, p1!.Id]);

        Assert.Equal(["p2", "p1"], (await svc.GetInScopeAsync(project)).Select(b => b.Segments[0].Text));

        // POSITIONS, not just order. Without the scope filter the system banners are still
        // returned in the same order - unlisted ids are pushed to the end in the order they were
        // already in - so asserting the order alone passes while their stored positions have been
        // rewritten by somebody with no authority over them. The values are what catch it.
        var system = await svc.GetInScopeAsync(null);
        Assert.Equal([s1!.Id, s2!.Id], system.Select(b => b.Id));
        Assert.Equal([0, 1], system.Select(b => b.SortOrder));
    }

    [Fact]
    public async Task PositionsStartFromZeroInEachScope()
    {
        // A new project banner belongs at the end of ITS group, not after every system banner.
        var (svc, db) = NewServiceWithDb(nameof(PositionsStartFromZeroInEachScope));
        var project = await SeedProjectAsync(db, "AP");
        await svc.CreateAsync(null, Save(Segment("s1")), "admin");
        await svc.CreateAsync(null, Save(Segment("s2")), "admin");
        var (first, _) = await svc.CreateAsync(project, Save(Segment("p1")), "admin");

        Assert.Equal(0, first!.SortOrder);
    }

    // --------------------------------------------------------------- editing

    [Fact]
    public async Task UpdatingReportsAMissingBannerSeparatelyFromARejectedOne()
    {
        // The controller turns these into 404 and 400, and collapsing them would answer "not
        // found" for a banner that exists and was merely refused.
        var svc = NewService(nameof(UpdatingReportsAMissingBannerSeparatelyFromARejectedOne));
        var (existing, _) = await svc.CreateAsync(null, Save(Segment()), "admin");

        var (_, missingError, notFound) = await svc.UpdateAsync(null, 9999, Save(Segment()), "admin");
        Assert.True(notFound);
        Assert.Null(missingError);

        var (_, rejectedError, stillThere) = await svc.UpdateAsync(null, 
            existing!.Id, Save(Segment(href: "javascript:alert(1)")), "admin");
        Assert.False(stillThere);
        Assert.NotNull(rejectedError);
    }

    [Fact]
    public async Task UpdatingReplacesTheSegmentsRatherThanAppending()
    {
        var svc = NewService(nameof(UpdatingReplacesTheSegmentsRatherThanAppending));
        var (created, _) = await svc.CreateAsync(null, Save(Segment("one"), Segment("two")), "admin");

        var (updated, _, _) = await svc.UpdateAsync(null, created!.Id, Save(Segment("replaced")), "admin");

        Assert.Single(updated!.Segments);
        Assert.Equal("replaced", updated.Segments[0].Text);
    }
}
