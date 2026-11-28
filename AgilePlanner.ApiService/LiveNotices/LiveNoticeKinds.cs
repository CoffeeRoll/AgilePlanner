namespace AgilePlanner.ApiService.LiveNotices;

/// <summary>
/// The kinds of thing a <see cref="LiveNotice"/> can name.
/// </summary>
public static class LiveNoticeKinds
{
    public const string Card = "card";
    public const string Sprint = "sprint";

    /// <summary>
    /// Something a plugin owns; the notice's plugin and topic say what.
    /// </summary>
    public const string Plugin = "plugin";
}
