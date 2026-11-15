using AgilePlanner.PluginSdk;

namespace AgilePlanner.Tests;

/// <summary>
/// A plugin's card hook that writes down what it is told, and can be made to answer or to fail.
/// </summary>
internal sealed class RecordingCardHook : ICardLifecycleHook
{
    public string Key => "recorder";

    public List<(CardLifecycleEvent Event, long CardId, string State)> Seen { get; } = [];

    /// <summary>
    /// What the hook returns, which the host stores on the card under <see cref="Key"/>.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Returns { get; set; }

    public bool Throws { get; set; }

    public Task<IReadOnlyDictionary<string, object?>?> OnCardEventAsync(
        CardLifecycleEvent lifecycleEvent, CardSnapshot card, CancellationToken ct)
    {
        Seen.Add((lifecycleEvent, card.Id, card.State));
        return Throws
            ? throw new InvalidOperationException("A plugin that fails.")
            : Task.FromResult(Returns);
    }
}
