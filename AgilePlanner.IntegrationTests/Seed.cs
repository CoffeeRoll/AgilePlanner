using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// What a browser test starts from, made through the API rather than the pages, so that each test
/// drives only the page it is about.
/// </summary>
/// <remarks>
/// The stack keeps its data between runs, so every name carries a fresh suffix. A new project is
/// a Kanban project, whose board has the columns Backlog, To Do, In Progress and Done.
/// </remarks>
public sealed class Seed(HttpClient admin)
{
    public sealed record ProjectRef(long Id, string Key, string Name);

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

    public sealed record CardRef(long Id, string Title, string State, uint Version);

    /// <summary>
    /// A suffix no earlier run used.
    /// </summary>
    public static string Unique() => Guid.NewGuid().ToString("N")[..8];

    public async Task<ProjectRef> ProjectAsync(ProjectType type = ProjectType.Kanban)
    {
        var name = $"E2E {Unique()}";
        var project = await SendAsync(HttpMethod.Post, "/api/v1/projects", new { name, type = (int)type });
        return new ProjectRef(project.GetProperty("id").GetInt64(), project.GetProperty("key").GetString()!, name);
    }

    public async Task<CardRef> CardAsync(ProjectRef project, string title) =>
        Card(await SendAsync(HttpMethod.Post, "/api/v1/cards", new { projectId = project.Id, title, type = 0 }));

    public async Task<CardRef> GetCardAsync(long id) =>
        Card(await SendAsync(HttpMethod.Get, $"/api/v1/cards/{id}", body: null));

    /// <summary>
    /// What a colleague does while a test has the card open: a change made somewhere else.
    /// </summary>
    public async Task<CardRef> SetStateAsync(long id, string state) =>
        Card(await SendAsync(HttpMethod.Put, $"/api/v1/cards/{id}/state", new { state }));

    private static CardRef Card(JsonElement card) => new(
        card.GetProperty("id").GetInt64(),
        card.GetProperty("title").GetString()!,
        card.GetProperty("state").GetString()!,
        card.GetProperty("version").GetUInt32());

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        var response = await admin.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }
}
