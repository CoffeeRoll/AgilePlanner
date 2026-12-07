using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// A Chromium driving the web app the AppHost started, signed in as a person would sign in.
/// </summary>
/// <remarks>
/// <para>
/// Every page is behind sign-in, so before this a change to one could only be checked by deploying
/// it and looking. These drive the real pages against the real API, through the app's own sign-in
/// form, as the seeded administrator unless a test names another of the seeded accounts.
/// </para>
/// <para>
/// Chromium is Playwright's own build, installed on first use into the machine's Playwright folder
/// (%LOCALAPPDATA%\ms-playwright on Windows) and reused after that. Set <c>AGP_E2E_HEADED=1</c> to
/// watch a run. A test that fails leaves a screenshot and a Playwright trace in
/// <c>TestResults/e2e</c> beside the test assembly; <c>playwright.ps1 show-trace</c> replays it.
/// </para>
/// </remarks>
public sealed class WebBrowser : IAsyncDisposable
{
    /// <summary>
    /// Somebody to sign in as: one of the accounts the identity provisioner seeds for local
    /// stacks, with the passwords it gives them.
    /// </summary>
    public sealed record Account(string Username, string Password, string DisplayName)
    {
        /// <summary>The system administrator, who may do anything.</summary>
        public static Account Admin { get; } = new("admin", "Admin123!", "Default Admin");

        /// <summary>An ordinary user, with no project until one is shared with them.</summary>
        public static Account Member { get; } = new("member", "Member123!", "Test Member");

        public static Account Alice { get; } = new("alice", "Alice123!", "Alice Nguyen");

        public static Account Bob { get; } = new("bob", "Bob123!", "Bob Ramirez");
    }

    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;

    private WebBrowser(IPlaywright playwright, IBrowser browser, Uri web)
    {
        _playwright = playwright;
        _browser = browser;
        Web = web;
    }

    /// <summary>
    /// Where the web app is served, as the AppHost published it.
    /// </summary>
    public Uri Web { get; }

    /// <summary>
    /// Where a failed test's screenshot and trace are written.
    /// </summary>
    public static string ResultsDirectory { get; } =
        Path.Combine(AppContext.BaseDirectory, "TestResults", "e2e");

    public static async Task<WebBrowser> StartAsync(Uri web)
    {
        // Idempotent: a Chromium already installed at this version is left alone.
        var installed = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (installed != 0)
        {
            throw new InvalidOperationException(
                $"Installing Playwright's Chromium failed with exit code {installed}.");
        }

        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("AGP_E2E_HEADED") != "1",
        });
        return new WebBrowser(playwright, browser, web);
    }

    /// <summary>
    /// The screen a session is shown on.
    /// </summary>
    public enum Screen
    {
        /// <summary>A desktop browser window, 1600x1000.</summary>
        Desktop,

        /// <summary>
        /// A phone held upright: 375x812, with touch, and the page laid out as a phone's browser
        /// lays it out, by its viewport meta tag (Specs/MobileLayout.md, Testing).
        /// </summary>
        Phone,

        /// <summary>The same phone on its side: 812x375, with touch.</summary>
        PhoneOnItsSide,
    }

    /// <summary>
    /// The phone's screen in CSS pixels, an iPhone's, as Specs/MobileLayout.md tests it.
    /// </summary>
    public static ViewportSize PhoneViewport { get; } = new() { Width = 375, Height = 812 };

    /// <summary>
    /// The phone's screen on its side.
    /// </summary>
    public static ViewportSize PhoneOnItsSideViewport { get; } = new() { Width = 812, Height = 375 };

    /// <summary>
    /// Runs one test's steps in a fresh browser session, signed in unless <paramref name="signedIn"/>
    /// is false. A failure keeps a screenshot and a trace of the session, named for the test, and is
    /// thrown again.
    /// </summary>
    /// <remarks>
    /// Whatever the steps check, the session also fails if the page throws an error nothing
    /// caught, or if the API answers any request with a server error. Either can leave a page
    /// looking right while something behind it broke.
    /// </remarks>
    public async Task RunAsync(
        string testName,
        Func<IPage, Task> steps,
        Account? account = null,
        Screen screen = Screen.Desktop,
        bool signedIn = true)
    {
        var phone = screen != Screen.Desktop;
        await using var context = await _browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Web.ToString(),
            // The AppHost serves the app and Keycloak with the machine's development certificate.
            IgnoreHTTPSErrors = true,
            ViewportSize = screen switch
            {
                Screen.Phone => PhoneViewport,
                Screen.PhoneOnItsSide => PhoneOnItsSideViewport,
                _ => new ViewportSize { Width = 1600, Height = 1000 },
            },
            IsMobile = phone,
            HasTouch = phone,
            Locale = "en-US",
        });
        context.SetDefaultTimeout(20_000);
        await context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true });
        var page = await context.NewPageAsync();
        var problems = new ConcurrentQueue<string>();
        page.PageError += (_, error) => problems.Enqueue($"The page threw: {error}");
        page.Response += (_, response) =>
        {
            var path = new Uri(response.Url).AbsolutePath;
            if (response.Status >= 500 && path.StartsWith("/api/", StringComparison.Ordinal))
            {
                problems.Enqueue($"{response.Request.Method} {path} answered {response.Status}");
            }
        };
        try
        {
            if (signedIn)
            {
                await SignInAsync(page, account ?? Account.Admin);
            }

            await steps(page);
            Assert.True(problems.IsEmpty, string.Join(Environment.NewLine, problems));
            await context.Tracing.StopAsync();
        }
        catch
        {
            Directory.CreateDirectory(ResultsDirectory);
            var name = Regex.Replace(testName, @"[^A-Za-z0-9_-]", "_");
            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ResultsDirectory, name + ".png"),
                FullPage = true,
            });
            await context.Tracing.StopAsync(new TracingStopOptions
            {
                Path = Path.Combine(ResultsDirectory, name + ".zip"),
            });
            throw;
        }
    }

    /// <summary>
    /// Signs in through the app's own form, and waits for the app to replace it.
    /// </summary>
    private static async Task SignInAsync(IPage page, Account account)
    {
        await page.GotoAsync("/");
        await page.GetByLabel("Username").FillAsync(account.Username);
        await page.GetByLabel("Password").FillAsync(account.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await page.GetByText("All projects").WaitForAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _browser.DisposeAsync();
        _playwright.Dispose();
    }
}
