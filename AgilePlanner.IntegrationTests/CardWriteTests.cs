using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// A card written through the whole running stack: the API as it is configured to run, against a
/// PostgreSQL the migrations built.
/// </summary>
/// <remarks>
/// A card write is a transaction, and how a transaction has to be started depends on how the
/// database connection is set up. The unit tests set a connection up the same way by hand. This
/// is the one place where nothing is set up by hand: if the two ever differ, every card write
/// fails in a deployment while every other test passes.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class CardWriteTests(AuthenticatedApi api)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACardIsCreatedChangedAndRemoved()
    {
        var project = await SendAsync(
            HttpMethod.Post, "/api/v1/projects", new { name = $"Stack check {Guid.NewGuid():N}" });
        var projectId = project.GetProperty("id").GetInt64();

        var card = await SendAsync(
            HttpMethod.Post, "/api/v1/cards", new { projectId, title = "Written through the stack", type = 0 });
        var cardId = card.GetProperty("id").GetInt64();
        Assert.Equal(1, card.GetProperty("number").GetInt32());

        var second = await SendAsync(
            HttpMethod.Post, "/api/v1/cards", new { projectId, title = "And a second", type = 0 });
        Assert.Equal(2, second.GetProperty("number").GetInt32());

        var closed = await SendAsync(HttpMethod.Put, $"/api/v1/cards/{cardId}/state", new { state = "Closed" });
        Assert.Equal("Closed", closed.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.String, closed.GetProperty("completedAt").ValueKind);

        var removed = await api.Admin.DeleteAsync($"/api/v1/cards/{cardId}", Cancel);
        Assert.True(removed.IsSuccessStatusCode, $"Deleting the card answered {(int)removed.StatusCode}.");
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        var response = await api.Admin.SendAsync(request, Cancel);
        var text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }
}
