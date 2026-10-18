using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// A user's own preferences, stored server-side so they follow the person between devices
/// (Specs/Internationalization.md 5.1).
/// </summary>
/// <remarks>
/// The storage is generic key/value and will hold any string under any key, so these pin the two
/// things the service exists to guarantee: only supported values get in, and one person's settings
/// are never visible to another.
/// </remarks>
public class UserPreferencesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (UserPreferencesService Service, ApplicationDbContext Db) NewService(string name)
    {
        var context = InMemoryDb.NewContext(name);
        return (new UserPreferencesService(new UserSettingRepository(context), TestMapper.Instance), context);
    }

    [Fact]
    public async Task A_user_who_never_chose_gets_null_and_the_supported_list()
    {
        var (svc, _) = NewService(nameof(A_user_who_never_chose_gets_null_and_the_supported_list));

        var prefs = await svc.GetAsync(Guid.NewGuid());

        // Null, not "en-US": the client negotiates from the browser when nobody has chosen.
        Assert.Null(prefs.Locale);
        Assert.Equal(["en-US"], prefs.SupportedLocales);
    }

    [Fact]
    public async Task A_supported_locale_is_stored_and_returned()
    {
        var (svc, _) = NewService(nameof(A_supported_locale_is_stored_and_returned));
        var user = Guid.NewGuid();

        var (updated, error) = await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = "en-US" });

        Assert.Null(error);
        Assert.Equal("en-US", updated!.Locale);
        Assert.Equal("en-US", (await svc.GetAsync(user)).Locale);
    }

    /// <summary>
    /// BCP 47 tags compare case-insensitively. Stored canonically, so nothing downstream has to.
    /// </summary>
    [Fact]
    public async Task Case_is_normalized_to_the_canonical_tag()
    {
        var (svc, db) = NewService(nameof(Case_is_normalized_to_the_canonical_tag));
        var user = Guid.NewGuid();

        await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = "  EN-us " });

        Assert.Equal("en-US", (await db.UserSettings.SingleAsync(Ct)).Value);
    }

    /// <summary>
    /// The table would happily store "fr-FR". The service must not, or a user picks a language the
    /// interface has no catalogs for and sees English while the setting claims otherwise.
    /// </summary>
    [Fact]
    public async Task An_unsupported_locale_is_refused_and_nothing_is_stored()
    {
        var (svc, db) = NewService(nameof(An_unsupported_locale_is_refused_and_nothing_is_stored));

        var (updated, error) = await svc.UpdateAsync(Guid.NewGuid(), new UpdateUserPreferencesDto { Locale = "fr-FR" });

        Assert.Null(updated);
        Assert.Equal("preferences.unsupportedLanguage", error?.Code);
        // The rejected input is not repeated back: it is free text a UI would display.
        Assert.DoesNotContain("fr-FR", error!.Detail);
        Assert.DoesNotContain("fr-FR", error.Args.Values.Select(v => v?.ToString()));
        Assert.Empty(await db.UserSettings.ToListAsync(Ct));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Clearing_removes_the_row_rather_than_storing_an_empty_value(string? cleared)
    {
        var (svc, db) = NewService(nameof(Clearing_removes_the_row_rather_than_storing_an_empty_value) + cleared?.Length);
        var user = Guid.NewGuid();
        await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = "en-US" });

        var (updated, error) = await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = cleared });

        Assert.Null(error);
        Assert.Null(updated!.Locale);
        // Gone, not blank. "Never chose" and "chose, then cleared" are one state, so they are one
        // shape in storage too.
        Assert.Empty(await db.UserSettings.ToListAsync(Ct));
    }

    /// <summary>
    /// The guard that matters. The storage is shared by every user, so a missing filter would hand
    /// one person's settings to everyone.
    /// </summary>
    [Fact]
    public async Task One_users_choice_is_invisible_to_another()
    {
        var (svc, _) = NewService(nameof(One_users_choice_is_invisible_to_another));
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();

        await svc.UpdateAsync(alice, new UpdateUserPreferencesDto { Locale = "en-US" });

        Assert.Equal("en-US", (await svc.GetAsync(alice)).Locale);
        Assert.Null((await svc.GetAsync(bob)).Locale);
    }

    [Fact]
    public async Task Changing_a_choice_updates_the_one_row_in_place()
    {
        var (svc, db) = NewService(nameof(Changing_a_choice_updates_the_one_row_in_place));
        var user = Guid.NewGuid();

        await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = "en-US" });
        await svc.UpdateAsync(user, new UpdateUserPreferencesDto { Locale = "EN-US" });

        // One row per user and key, matching the unique index the migration creates.
        Assert.Single(await db.UserSettings.ToListAsync(Ct));
    }

    /// <summary>
    /// The profile reads the locale row by key and ignores the rest, which is the shape work it owns.
    /// </summary>
    [Fact]
    public void The_profile_reads_the_locale_row_and_nothing_else()
    {
        var rows = new List<UserSetting>
        {
            new() { Key = "something-later", Value = "ignored" },
            new() { Key = UserSettingKeys.Locale, Value = "en-US" },
        };

        var dto = TestMapper.Instance.Map<UserPreferencesDto>(rows);

        Assert.Equal("en-US", dto.Locale);
        // Enrichment is the service's: the profile leaves it alone.
        Assert.Empty(dto.SupportedLocales);
    }
}
