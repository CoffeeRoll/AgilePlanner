using System.Net.Http;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Account;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The signed-in person's own settings: their name, and the language the app speaks to them.
/// </summary>
/// <remarks>
/// These change the administrator every other test signs in as, so each puts back what it
/// changed, whether it passes or not.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class ProfileTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    [Fact]
    public async Task ANameChangedOnTheProfileIsSaved()
    {
        var before = await _seed.MeAsync();
        var first = $"Renamed {Seed.Unique()}";
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(ANameChangedOnTheProfileIsSaved), async page =>
            {
                await page.GotoAsync("/profile");
                var main = page.GetByRole(AriaRole.Main);
                await main.GetByLabel("First name").FillAsync(first);
                await main.GetByRole(AriaRole.Button, new() { Name = "Save changes", Exact = true }).ClickAsync();
                await Expect(page.GetByText("Profile saved.")).ToBeVisibleAsync();

                await page.ReloadAsync();
                await Expect(main.GetByLabel("First name")).ToHaveValueAsync(first);
            });

            Assert.Equal(first, (await _seed.MeAsync()).FirstName);
        }
        finally
        {
            await _seed.SendAsync(HttpMethod.Put, "/api/v1/users/me", new UpdateProfileDto
            {
                FirstName = before.FirstName,
                LastName = before.LastName,
                ProfileImageUrl = before.ProfileImageUrl,
            });
        }
    }

    /// <summary>
    /// The language is "Automatic" (the browser's) until one is chosen, and the choice is kept
    /// with the account rather than the browser.
    /// </summary>
    [Fact]
    public async Task AChosenLanguageIsKeptWithTheAccount()
    {
        var browser = await api.BrowserAsync();
        try
        {
            await browser.RunAsync(nameof(AChosenLanguageIsKeptWithTheAccount), async page =>
            {
                await page.GotoAsync("/profile");
                var language = page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Combobox, new() { Name = "Display language" });
                await Expect(language).ToContainTextAsync("Automatic");

                await language.ClickAsync();
                // Saved as soon as it is chosen; the session waits for the save before it closes.
                await page.RunAndWaitForResponseAsync(
                    () => page.GetByRole(AriaRole.Option, new() { Name = "American English" })
                        .Or(page.GetByRole(AriaRole.Option, new() { Name = "English (United States)" })).ClickAsync(),
                    response => response.Url.EndsWith("/api/v1/users/me/preferences") && response.Request.Method == "PUT");
                await Expect(language).Not.ToContainTextAsync("Automatic");
            });

            var preferences = await _seed.SendAsync<UserPreferencesDto>(HttpMethod.Get, "/api/v1/users/me/preferences");
            Assert.Equal("en-US", preferences.Locale);
        }
        finally
        {
            await _seed.SendAsync(HttpMethod.Put, "/api/v1/users/me/preferences", new UpdateUserPreferencesDto { Locale = null });
        }
    }
}
