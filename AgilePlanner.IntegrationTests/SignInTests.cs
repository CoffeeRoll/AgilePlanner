using System.Threading.Tasks;
using Microsoft.Playwright;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The web app signs a person in through its own form and shows them their projects.
/// </summary>
/// <remarks>
/// Every other browser test starts from this, so when it fails it is the one to read first: the
/// rest will have failed for the same reason.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class SignInTests(AuthenticatedApi api)
{
    [Fact]
    public async Task SigningInShowsTheProjects()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(SigningInShowsTheProjects), async page =>
        {
            await Assertions.Expect(page.GetByText("All projects")).ToBeVisibleAsync();
            await Assertions.Expect(page.GetByLabel("Password")).ToHaveCountAsync(0);
        });
    }
}
