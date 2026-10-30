namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Where something sits in a search's text: a character offset and a length.
/// </summary>
public readonly record struct TextSpan(int At, int Length)
{
    /// <summary>
    /// Not in any text: the search came as a filter.
    /// </summary>
    public static TextSpan None { get; } = new(-1, 0);
}
