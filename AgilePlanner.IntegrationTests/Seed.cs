using System;
using System.Linq;
using System.Net;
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
    /// The built-in card types a test creates, by the ids the API takes.
    /// </summary>
    public enum CardType
    {
        Task = 0,
        Bug = 1,
        Story = 2,
        Epic = 3,
        ProgramEpic = 5,
        Milestone = 6,
        Feature = 8,
    }

    /// <summary>
    /// A sprint's status, by the numbers the API gives it.
    /// </summary>
    public enum SprintStatus
    {
        Planned = 0,
        Active = 1,
        Completed = 2,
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

    /// <summary>
    /// Deletes a card; a project that archives deleted cards (the default) keeps it, restorable.
    /// </summary>
    public Task DeleteCardAsync(long id) =>
        SendAsync(HttpMethod.Delete, $"/api/v1/cards/{id}");

    /// <summary>
    /// The cards in a project's backlog: on no sprint and no board.
    /// </summary>
    public Task<CardDto[]> BacklogAsync(ProjectDto project) =>
        SendAsync<CardDto[]>(HttpMethod.Get, $"/api/v1/cards?backlogProjectId={project.Id}");

    public Task<SprintDto> SprintAsync(ProjectDto project, string name, DateTime? start = null, DateTime? end = null) =>
        SendAsync<SprintDto>(HttpMethod.Post, "/api/v1/sprints",
            new CreateSprintDto { ProjectId = project.Id, Name = name, StartDate = start, EndDate = end });

    public Task<SprintDto> GetSprintAsync(long id) =>
        SendAsync<SprintDto>(HttpMethod.Get, $"/api/v1/sprints/{id}");

    /// <summary>
    /// A sprint that is running: dated from today for two weeks, and activated.
    /// </summary>
    public async Task<SprintDto> ActiveSprintAsync(ProjectDto project, string name)
    {
        var today = DateTime.UtcNow.Date;
        var sprint = await SprintAsync(project, name, today, today.AddDays(14));
        await SendAsync(HttpMethod.Post, $"/api/v1/sprints/{sprint.Id}/activate");
        return await GetSprintAsync(sprint.Id);
    }

    /// <summary>
    /// Completes a running sprint: its finished work is archived with it, the rest goes back to
    /// the backlog.
    /// </summary>
    public async Task<SprintDto> CompleteSprintAsync(long id)
    {
        await SendAsync(HttpMethod.Post, $"/api/v1/sprints/{id}/complete");
        return await GetSprintAsync(id);
    }

    /// <summary>
    /// An epic in the project, and the cards it holds.
    /// </summary>
    public async Task<CardDto> EpicAsync(ProjectDto project, string title, params CardDto[] holding)
    {
        var epic = await CardAsync(project, title, c => c.Type = (int)CardType.Epic);
        foreach (var card in holding)
        {
            await SendAsync(HttpMethod.Put, $"/api/v1/cards/{card.Id}/epic", new AssignCardEpicDto { EpicId = epic.Id });
        }
        return await GetCardAsync(epic.Id);
    }

    public Task<RequirementDto> RequirementAsync(ProjectDto project, string title, string? status = null) =>
        SendAsync<RequirementDto>(HttpMethod.Post, "/api/v1/requirements",
            new CreateRequirementDto { ProjectId = project.Id, Title = title, Status = status });

    public Task<RequirementDto> GetRequirementAsync(long id) =>
        SendAsync<RequirementDto>(HttpMethod.Get, $"/api/v1/requirements/{id}");

    /// <summary>
    /// A test plan with steps, each a thing to do and what should happen.
    /// </summary>
    public async Task<TestPlanDto> TestPlanAsync(ProjectDto project, string title, params (string Do, string Expect)[] steps)
    {
        var plan = await SendAsync<TestPlanDto>(HttpMethod.Post, "/api/v1/testplans",
            new CreateTestPlanDto { ProjectId = project.Id, Title = title });
        await SendAsync(HttpMethod.Put, $"/api/v1/testplans/{plan.Id}/steps", new SaveTestPlanStepsDto
        {
            Steps = [.. steps.Select(s => new SaveTestPlanStepDto { Description = s.Do, ExpectedResult = s.Expect })],
        });
        return await GetTestPlanAsync(plan.Id);
    }

    public Task<TestPlanDto> GetTestPlanAsync(long id) =>
        SendAsync<TestPlanDto>(HttpMethod.Get, $"/api/v1/testplans/{id}");

    /// <summary>
    /// Shares a project with a seeded account, in a role: 0 member, 1 admin, 2 observer.
    /// </summary>
    public async Task AddMemberAsync(ProjectDto project, WebBrowser.Account account, int role)
    {
        var users = await SendAsync<UserDto[]>(HttpMethod.Get, "/api/v1/users");
        var user = users.Single(u => u.Username == account.Username);
        await SendAsync(HttpMethod.Post, $"/api/v1/projects/{project.Id}/members",
            new AddProjectMemberDto { UserId = user.Id, Role = role });
    }

    /// <summary>
    /// Makes a project visible to its members only. A new project is visible to everyone signed
    /// in, read-only to those not on it.
    /// </summary>
    public Task MembersOnlyAsync(ProjectDto project) =>
        SendAsync(HttpMethod.Put, $"/api/v1/projects/{project.Id}",
            new UpdateProjectDto { Name = project.Name, Type = project.Type, IsPublic = false });

    /// <summary>
    /// The signed-in administrator, as the app knows them.
    /// </summary>
    public Task<UserDto> MeAsync() =>
        SendAsync<UserDto>(HttpMethod.Get, "/api/v1/users/me");

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var response = await SendOnceAllowedAsync(method, path, body);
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
        using var response = await SendOnceAllowedAsync(method, path, body);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} answered {(int)response.StatusCode}: {text}");
    }

    /// <summary>
    /// Sends a request, waiting out the API's rate limit when it answers 429.
    /// </summary>
    /// <remarks>
    /// The whole suite runs as one administrator, so its seeding and its browsers share one
    /// per-user budget of requests a minute. The local stack raises that budget far past what the
    /// suite spends (AgilePlanner.AppHost), but a stack started with the deployed limit can still
    /// run out of it; the limit says when to come back, and the seed waits rather than failing a
    /// test that did nothing wrong.
    /// </remarks>
    private async Task<HttpResponseMessage> SendOnceAllowedAsync(HttpMethod method, string path, object? body)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType());
            }
            var response = await admin.SendAsync(request, TestContext.Current.CancellationToken);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt == 3)
            {
                return response;
            }
            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10);
            response.Dispose();
            await Task.Delay(wait + TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        }
    }
}
