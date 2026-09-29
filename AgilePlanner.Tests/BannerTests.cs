using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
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
/// The second is dismissal. A dismissed banner stays hidden from that reader until it is next
/// edited, so "who may dismiss what" has to be decided by the banner rather than the caller, and
/// an edit has to bring it back for everyone who had hidden it.
/// </remarks>
public class BannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BannerService NewService(string name)
    {
        var context = InMemoryDb.NewContext(name);
        return new BannerService(
            new BannerRepository(context),
            NullLogger<BannerService>.Instance,
            TestMapper.Instance);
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

        var (banner, error) = await svc.CreateAsync(Save(Segment(href: href)), "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
        Assert.Contains("link", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://example.com/status")]
    [InlineData("http://example.com/status")]
    [InlineData("/projects/1/board")]
    public async Task AcceptsHttpLinksAndPathsWithinTheApp(string href)
    {
        var svc = NewService(nameof(AcceptsHttpLinksAndPathsWithinTheApp) + href);

        var (banner, error) = await svc.CreateAsync(Save(Segment(href: href)), "admin");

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

        var (banner, error) = await svc.CreateAsync(Save(Segment(color: color)), "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
        Assert.Contains("hex", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("#c62828")]
    [InlineData("#FFF")]
    public async Task AcceptsShortAndLongHexColours(string color)
    {
        var svc = NewService(nameof(AcceptsShortAndLongHexColours) + color);

        var (banner, error) = await svc.CreateAsync(Save(Segment(color: color)), "admin");

        Assert.Null(error);
        Assert.Equal(color, banner!.Segments[0].Color);
    }

    [Fact]
    public async Task RefusesABackgroundColourThatIsNotHex()
    {
        var svc = NewService(nameof(RefusesABackgroundColourThatIsNotHex));

        var dto = Save(Segment());
        dto.BackgroundColor = "url(javascript:alert(1))";
        var (banner, error) = await svc.CreateAsync(dto, "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
    }

    // -------------------------------------------------------------- segments

    [Fact]
    public async Task DropsEmptySegmentsButKeepsWhitespaceOnesAsSeparators()
    {
        // The distinction the whole spacing behaviour rests on. An untouched row is EMPTY and
        // disappears; a row holding a space is a SEPARATOR somebody typed on purpose, and
        // dropping it is what ran every segment together.
        var svc = NewService(nameof(DropsEmptySegmentsButKeepsWhitespaceOnesAsSeparators));

        var (kept, keptError) = await svc.CreateAsync(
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

        var (banner, error) = await svc.CreateAsync(Save(Segment("  "), Segment("")), "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task RefusesMoreSegmentsThanCanBeRendered()
    {
        var svc = NewService(nameof(RefusesMoreSegmentsThanCanBeRendered));

        var many = Enumerable.Range(0, 51).Select(i => Segment($"part {i}")).ToArray();
        var (banner, error) = await svc.CreateAsync(Save(many), "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task RefusesASegmentLongerThanANotice()
    {
        var svc = NewService(nameof(RefusesASegmentLongerThanANotice));

        var (banner, error) = await svc.CreateAsync(Save(Segment(new string('x', 501))), "admin");

        Assert.Null(banner);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task KeepsTheSpacesAnAuthorTypedAroundASegment()
    {
        // Segments are separate fields, so the gap between two of them can only be typed at the
        // end of one or the start of the next. Trimming here is what crushed them together.
        var svc = NewService(nameof(KeepsTheSpacesAnAuthorTypedAroundASegment));

        var (banner, _) = await svc.CreateAsync(Save(Segment("Maintenance "), Segment("Saturday")), "admin");

        Assert.Equal(["Maintenance ", "Saturday"], banner!.Segments.Select(s => s.Text));
    }

    // ------------------------------------------------------------- dismissal

    [Fact]
    public void IsNotDismissibleUnlessTheAuthorSaysSo()
    {
        // The default is the whole safety property: a banner that arrives without the field set
        // is one nobody can permanently hide from themselves.
        Assert.False(new SaveBannerDto { Segments = [] }.IsDismissible);
        Assert.False(new Banner().IsDismissible);
    }

    [Fact]
    public async Task RefusesToDismissABannerThatIsNotDismissible()
    {
        // The guard that matters most. A non-dismissible banner is usually the one an
        // administrator most wants seen, and a dismissal written for it cannot be undone.
        var svc = NewService(nameof(RefusesToDismissABannerThatIsNotDismissible));
        var (banner, _) = await svc.CreateAsync(Save(Segment()), "admin");

        var dismissed = await svc.DismissAsync(banner!.Id, Guid.NewGuid());

        Assert.False(dismissed);
    }

    [Fact]
    public async Task DismissingTwiceIsNotAnError()
    {
        // Two tabs, or an impatient second click. Neither should surface a duplicate-key failure.
        var svc = NewService(nameof(DismissingTwiceIsNotAnError));
        var dto = Save(Segment());
        dto.IsDismissible = true;
        var (banner, _) = await svc.CreateAsync(dto, "admin");
        var user = Guid.NewGuid();

        Assert.True(await svc.DismissAsync(banner!.Id, user));
        Assert.True(await svc.DismissAsync(banner.Id, user));
    }

    [Fact]
    public async Task ADismissalHidesTheBannerFromThatUserAlone()
    {
        var svc = NewService(nameof(ADismissalHidesTheBannerFromThatUserAlone));
        var dto = Save(Segment("Dismissible notice"));
        dto.IsDismissible = true;
        var (dismissible, _) = await svc.CreateAsync(dto, "admin");
        var (permanent, _) = await svc.CreateAsync(Save(Segment("Permanent notice")), "admin");

        var reader = Guid.NewGuid();
        var everyoneElse = Guid.NewGuid();
        await svc.DismissAsync(dismissible!.Id, reader);

        var forReader = await svc.GetVisibleAsync(reader);
        var forOther = await svc.GetVisibleAsync(everyoneElse);

        Assert.Equal([permanent!.Id], forReader.Select(b => b.Id));
        Assert.Equal(2, forOther.Count);
    }

    [Fact]
    public async Task TurningOffDismissibleBringsTheBannerBackForPeopleWhoDismissedIt()
    {
        // The reader who most needs to see a notice that has just been made non-optional is
        // exactly the one who dismissed it while it was optional. Leaving the dismissal standing
        // makes "not dismissible" mean "nobody may hide it FROM NOW ON", which is not what an
        // administrator turning the switch off is asking for.
        var svc = NewService(nameof(TurningOffDismissibleBringsTheBannerBackForPeopleWhoDismissedIt));
        var dto = Save(Segment("Read this"));
        dto.IsDismissible = true;
        var (banner, _) = await svc.CreateAsync(dto, "admin");
        var reader = Guid.NewGuid();
        await svc.DismissAsync(banner!.Id, reader);
        Assert.Empty(await svc.GetVisibleAsync(reader));

        var pinned = Save(Segment("Read this"));
        pinned.IsDismissible = false;
        await svc.UpdateAsync(banner.Id, pinned, "admin");

        Assert.Single(await svc.GetVisibleAsync(reader));
    }

    [Fact]
    public async Task AnyEditShowsTheBannerAgainToEveryoneWhoDismissedIt()
    {
        // The rule is deliberately "every edit", not "every edit that changes the text". An
        // edited banner is one an administrator has just decided something about, and the people
        // who dismissed the old one are exactly the people who have not seen that decision.
        // Predicting which edits re-show it is the worse trade: "I changed the colour and nobody
        // saw it" beats seeing a notice twice.
        var svc = NewService(nameof(AnyEditShowsTheBannerAgainToEveryoneWhoDismissedIt));
        var dto = Save(Segment("Notice"));
        dto.IsDismissible = true;
        var (banner, _) = await svc.CreateAsync(dto, "admin");
        var reader = Guid.NewGuid();
        await svc.DismissAsync(banner!.Id, reader);
        Assert.Empty(await svc.GetVisibleAsync(reader));

        // Same text, same flags. Only the colour moved, and it still comes back.
        var recoloured = Save(Segment("Notice"));
        recoloured.IsDismissible = true;
        recoloured.BackgroundColor = "#fff4e5";
        await svc.UpdateAsync(banner.Id, recoloured, "admin");

        Assert.Single(await svc.GetVisibleAsync(reader));
    }

    [Fact]
    public async Task ReorderingIsNotAnEditAndDoesNotReviveDismissals()
    {
        // The boundary of the rule above. Dragging the strip into a different order is not a
        // decision about any one banner, and re-showing every dismissed notice because somebody
        // tidied the list would make the ordering unusable.
        var svc = NewService(nameof(ReorderingIsNotAnEditAndDoesNotReviveDismissals));
        var dto = Save(Segment("Dismissed"));
        dto.IsDismissible = true;
        var (dismissed, _) = await svc.CreateAsync(dto, "admin");
        var (other, _) = await svc.CreateAsync(Save(Segment("Other")), "admin");
        var reader = Guid.NewGuid();
        await svc.DismissAsync(dismissed!.Id, reader);

        await svc.ReorderAsync([other!.Id, dismissed.Id]);

        Assert.Equal(["Other"], (await svc.GetVisibleAsync(reader)).Select(b => b.Segments[0].Text));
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
        await svc.CreateAsync(dto, "admin");

        Assert.Empty(await svc.GetVisibleAsync(Guid.NewGuid()));
        Assert.Single(await svc.GetAllAsync());
    }

    [Fact]
    public async Task AnUnresolvedUserStillSeesTheActiveBanners()
    {
        // Somebody whose profile has not been provisioned yet has no dismissals, and showing them
        // nothing would hide exactly the notices a new arrival most needs.
        var svc = NewService(nameof(AnUnresolvedUserStillSeesTheActiveBanners));
        await svc.CreateAsync(Save(Segment()), "admin");

        Assert.Single(await svc.GetVisibleAsync(null));
    }

    [Fact]
    public async Task NewBannersAppendToTheEndOfTheStrip()
    {
        // A new banner has no position until somebody drags it, and the only answer that does not
        // surprise anyone is "after the ones already there".
        var svc = NewService(nameof(NewBannersAppendToTheEndOfTheStrip));
        await svc.CreateAsync(Save(Segment("first")), "admin");
        await svc.CreateAsync(Save(Segment("second")), "admin");
        await svc.CreateAsync(Save(Segment("third")), "admin");

        var ordered = await svc.GetVisibleAsync(null);

        Assert.Equal(["first", "second", "third"], ordered.Select(b => b.Segments[0].Text));
    }

    [Fact]
    public async Task ReorderingSetsTheOrderFromTheIdsGiven()
    {
        var svc = NewService(nameof(ReorderingSetsTheOrderFromTheIdsGiven));
        var (a, _) = await svc.CreateAsync(Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(Save(Segment("b")), "admin");
        var (c, _) = await svc.CreateAsync(Save(Segment("c")), "admin");

        await svc.ReorderAsync([c!.Id, a!.Id, b!.Id]);

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["c", "a", "b"], ordered.Select(x => x.Segments[0].Text));
    }

    [Fact]
    public async Task EditingABannerDoesNotMoveIt()
    {
        // The reason position left the save shape. While the editor carried a sort order, saving
        // sent whatever it defaulted to, so fixing a typo silently moved the banner.
        var svc = NewService(nameof(EditingABannerDoesNotMoveIt));
        var (a, _) = await svc.CreateAsync(Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(Save(Segment("b")), "admin");
        await svc.ReorderAsync([b!.Id, a!.Id]);

        await svc.UpdateAsync(a.Id, Save(Segment("a, corrected")), "admin");

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["b", "a, corrected"], ordered.Select(x => x.Segments[0].Text));
    }

    [Fact]
    public async Task ReorderingLeavesBannersTheCallerDidNotMentionAfterTheOnesItDid()
    {
        // A client one banner out of date - somebody else added one while a drag was in flight -
        // must not delete it from the ordering or collapse it to the front.
        var svc = NewService(nameof(ReorderingLeavesBannersTheCallerDidNotMentionAfterTheOnesItDid));
        var (a, _) = await svc.CreateAsync(Save(Segment("a")), "admin");
        var (b, _) = await svc.CreateAsync(Save(Segment("b")), "admin");
        var (unknown, _) = await svc.CreateAsync(Save(Segment("added meanwhile")), "admin");

        await svc.ReorderAsync([b!.Id, a!.Id]);

        var ordered = await svc.GetVisibleAsync(null);
        Assert.Equal(["b", "a", "added meanwhile"], ordered.Select(x => x.Segments[0].Text));
        Assert.Contains(ordered, x => x.Id == unknown!.Id);
    }

    // --------------------------------------------------------------- editing

    [Fact]
    public async Task UpdatingReportsAMissingBannerSeparatelyFromARejectedOne()
    {
        // The controller turns these into 404 and 400, and collapsing them would answer "not
        // found" for a banner that exists and was merely refused.
        var svc = NewService(nameof(UpdatingReportsAMissingBannerSeparatelyFromARejectedOne));
        var (existing, _) = await svc.CreateAsync(Save(Segment()), "admin");

        var (_, missingError, notFound) = await svc.UpdateAsync(9999, Save(Segment()), "admin");
        Assert.True(notFound);
        Assert.Null(missingError);

        var (_, rejectedError, stillThere) = await svc.UpdateAsync(
            existing!.Id, Save(Segment(href: "javascript:alert(1)")), "admin");
        Assert.False(stillThere);
        Assert.NotNull(rejectedError);
    }

    [Fact]
    public async Task UpdatingReplacesTheSegmentsRatherThanAppending()
    {
        var svc = NewService(nameof(UpdatingReplacesTheSegmentsRatherThanAppending));
        var (created, _) = await svc.CreateAsync(Save(Segment("one"), Segment("two")), "admin");

        var (updated, _, _) = await svc.UpdateAsync(created!.Id, Save(Segment("replaced")), "admin");

        Assert.Single(updated!.Segments);
        Assert.Equal("replaced", updated.Segments[0].Text);
    }
}
