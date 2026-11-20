using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Account;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// What a browser test starts from, made through the API rather than the pages, so that each test
/// drives only the page it is about.
/// </summary>
/// <remarks>
/// <para>
/// The stack keeps its data between runs, so every name carries a fresh suffix, and every test
/// makes its own project. A new project is a Kanban project unless asked otherwise, whose board
/// has the columns Backlog, To Do, In Progress and Done.
/// </para>
/// <para>
/// Requests and answers are the API's own DTOs, so that a change to one breaks the build here
/// rather than a test at run time.
/// </para>
/// </remarks>
public sealed class Seed(HttpClient admin)
{
    /// <summary>
    /// The kinds of project the API creates, by the numbers it takes. A Generic project has every
    /// feature turned on, and its board has the columns To Do, In Progress and Done.
    /// </summary>
    public enum ProjectType
    {
        Kanban = 0,
        Scrum = 1,
        Waterfall = 2,
        IssueTracker = 3,
        Generic = 4,
    }

    /// <summary>
    /// A suffix no earlier run used.
    /// </summary>
    public static string Unique() => Guid.NewGuid().ToString("N")[..8];

    public Task<ProjectDto> ProjectAsync(ProjectType type = ProjectType.Kanban) =>
        SendAsync<ProjectDto>(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectDto { Name = $"E2E {Unique()}", Type = (int)type });

    public Task<ProjectDto> GetProjectAsync(long id) =>
        SendAsync<ProjectDto>(HttpMethod.Get, $"/api/v1/projects/{id}");

    /// <summary>
    /// A card in the project's backlog, as a Task unless <paramref name="with"/> says otherwise.
    /// </summary>
    public Task<CardDto> CardAsync(ProjectDto project, string title, Action<CreateCardDto>? with = null)
    {
        var card = new CreateCardDto { ProjectId = project.Id, Title = title };
        with?.Invoke(card);
        return SendAsync<CardDto>(HttpMethod.Post, "/api/v1/cards", card);
    }

    public Task<CardDto> GetCardAsync(long id) =>
        SendAsync<CardDto>(HttpMethod.Get, $"/api/v1/cards/{id}");

    /// <summary>
    /// What a colleague does while a test has the card open: a change made somewhere else.
    /// </summary>
    public Task<CardDto> SetStateAsync(long id, string state) =>
        SendAsync<CardDto>(HttpMethod.Put, $"/api/v1/cards/{id}/state", new SetCardStateDto { State = state });

    /// <summary>
    /// Changes a card as its editor would: the card as it stands, read as an update (the two share
    /// their field names), changed, and saved.
    /// </summary>
    public async Task<CardDto> UpdateCardAsync(long id, Action<UpdateCardDto> change)
    {
        var card = await SendAsync<UpdateCardDto>(HttpMethod.Get, $"/api/v1/cards/{id}");
        change(card);
        return await SendAsync<CardDto>(HttpMethod.Put, $"/api/v1/cards/{id}", card);
    }

    public Task<SprintDto> SprintAsync(ProjectDto project, string name, DateTime? start = null, DateTime? end = null) =>
        SendAsync<SprintDto>(HttpMethod.Post, "/api/v1/sprints",
            new CreateSprintDto { ProjectId = project.Id, Name = name, StartDate = start, EndDate = end });

    /// <summary>
    /// The signed-in administrator, as the app knows them.
    /// </summary>
    public Task<UserDto> MeAsync() =>
        SendAsync<UserDto>(HttpMethod.Get, "/api/v1/users/me");

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }
        using var response = await admin.SendAsync(request, TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Fail($"{method} {path} answered {(int)response.StatusCode}: {text}");
        }
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// A request whose answer the test does not need.
    /// </summary>
    public async Task SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }
        using var response = await admin.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} answered {(int)response.StatusCode}: {text}");
    }
}
