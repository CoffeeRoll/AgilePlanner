using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a banner, or the order of the banners, can be refused for.
/// </summary>
/// <remarks>
/// The web client's own sentences for these are in its en-US catalog under <c>errors.banners</c>.
/// </remarks>
public static class BannerErrors
{
    public static ApiError BackgroundColor() => new(
        "banners.backgroundColor",
        "Background color must be a hex value such as #f5f5f5.");

    public static ApiError SegmentTooLong(int maxLength) => new(
        "banners.segmentTooLong",
        $"A banner segment may be at most {maxLength} characters.",
        ("count", maxLength));

    public static ApiError SegmentColor(string color) => new(
        "banners.segmentColor",
        $"Segment color must be a hex value such as #c62828, not {color}.",
        ("color", color));

    public static ApiError UnsafeLink() => new(
        "banners.unsafeLink",
        "A link must start with http://, https://, or / for a page in this app.");

    public static ApiError NoText() => new(
        "banners.noText",
        "A banner needs at least one segment of text.");

    public static ApiError TooManySegments(int max) => new(
        "banners.tooManySegments",
        $"A banner may have at most {max} segments.",
        ("count", max));

    public static ApiError EmptyOrder() => new(
        "banners.emptyOrder",
        "An order needs at least one banner.");

    public static ApiError RepeatedInOrder() => new(
        "banners.repeatedInOrder",
        "The same banner appears more than once in the order.");
}
