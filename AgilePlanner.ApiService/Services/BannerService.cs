using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// System banners: the strip of notices below the navigation bar.
/// </summary>
public partial class BannerService(
    IBannerRepository _banners,
    ILogger<BannerService> _logger,
    IMapper _mapper) : IBannerService
{
    /// <summary>
    /// Segments per banner. NOT a product limit - the ticket is explicit that the number of
    /// BANNERS is uncapped - but a banner of ten thousand runs is a rendering accident rather
    /// than a message, and the strip still has to lay out on a phone.
    /// </summary>
    private const int MaxSegments = 50;

    /// <summary>
    /// Characters per segment. A banner is a notice, not an article; anything longer belongs
    /// behind one of its links.
    /// </summary>
    private const int MaxSegmentLength = 500;

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColor();

    public async Task<IReadOnlyList<BannerDto>> GetAllAsync() =>
        _mapper.Map<List<BannerDto>>(await _banners.GetAllAsync());

    /// <summary>
    /// What this user should actually see: the active banners, minus the ones they dismissed.
    /// </summary>
    /// <remarks>
    /// Filtering happens HERE rather than in the browser. A dismissed banner that is merely
    /// hidden by CSS is still in the payload, which makes "dismissed" a display trick rather
    /// than a fact.
    /// </remarks>
    public async Task<IReadOnlyList<BannerDto>> GetVisibleAsync(Guid? userId)
    {
        var active = await _banners.GetActiveAsync();
        if (userId is null)
        {
            return _mapper.Map<List<BannerDto>>(active);
        }

        var dismissed = (await _banners.GetDismissedIdsAsync(userId.Value)).ToHashSet();
        var visible = active.Where(b => !dismissed.Contains(b.Id)).ToList();
        return _mapper.Map<List<BannerDto>>(visible);
    }

    public async Task<(BannerDto? Banner, string? Error)> CreateAsync(SaveBannerDto dto, string author)
    {
        var (segments, error) = Normalize(dto);
        if (error is not null)
        {
            return (null, error);
        }

        var now = DateTimeOffset.UtcNow;
        var created = await _banners.AddAsync(new Banner
        {
            Segments = segments!,
            BackgroundColor = NormalizeColor(dto.BackgroundColor),
            IsActive = dto.IsActive,
            IsDismissible = dto.IsDismissible,
            // Appended, because a new banner has no position until somebody drags it. Assigned
            // here rather than sent by the client so saving can never move a banner.
            SortOrder = await _banners.NextSortOrderAsync(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByName = author,
        });
        _logger.LogInformation("Created banner {Id} with {Count} segment(s), dismissible={Dismissible}",
            created.Id, segments!.Count, dto.IsDismissible);
        return (_mapper.Map<BannerDto>(created), null);
    }

    public async Task<(BannerDto? Banner, string? Error, bool NotFound)> UpdateAsync(
        long id, SaveBannerDto dto, string author)
    {
        var existing = await _banners.GetByIdAsync(id);
        if (existing is null)
        {
            return (null, null, true);
        }

        var (segments, error) = Normalize(dto);
        if (error is not null)
        {
            return (null, error, false);
        }

        existing.Segments = segments!;
        existing.BackgroundColor = NormalizeColor(dto.BackgroundColor);
        existing.IsActive = dto.IsActive;
        existing.IsDismissible = dto.IsDismissible;
        // SortOrder is NOT touched here. Position belongs to the drag-and-drop ordering, and an
        // edit that carried one would move the banner every time somebody fixed a typo.
        existing.UpdatedAt = DateTimeOffset.UtcNow;
        existing.CreatedByName = author;

        var saved = await _banners.UpdateAsync(existing);
        return (_mapper.Map<BannerDto>(saved), null, false);
    }

    public Task<bool> DeleteAsync(long id) => _banners.DeleteAsync(id);

    /// <summary>
    /// Rewrites every banner's position from the order the ids arrive in.
    /// </summary>
    /// <remarks>
    /// The whole list rather than one moved banner, because that is what a drag produces and it
    /// is the only form that cannot leave the order ambiguous. Sending "banner 7 is now third"
    /// needs the server to reason about what the client was looking at; sending the list states
    /// the result outright.
    /// </remarks>
    public Task<bool> ReorderAsync(IReadOnlyList<long> ids) => _banners.ReorderAsync(ids);

    public Task<bool> DismissAsync(long id, Guid userId) => _banners.DismissAsync(id, userId);

    private static string? NormalizeColor(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Trims the submitted segments and refuses anything that could not be rendered safely.
    /// </summary>
    /// <remarks>
    /// THIS IS THE SECURITY BOUNDARY, and it lives in the service so it holds for every caller
    /// rather than only the controller that happens to exist today. A colour reaches the browser
    /// inside a style attribute and a link inside an href, so:
    /// <list type="bullet">
    /// <item>colours must match #rgb or #rrggbb exactly, which leaves no room for a value that
    /// closes the declaration and starts another one;</item>
    /// <item>links must be http(s) or a path inside the app, which rules out javascript: and
    /// data: outright rather than trusting the browser to ignore them;</item>
    /// <item>a path must not begin with two slashes, because a protocol-relative URL reads as a
    /// path and navigates to another origin.</item>
    /// </list>
    /// </remarks>
    private static (List<BannerSegment>? Segments, string? Error) Normalize(SaveBannerDto dto)
    {
        var background = NormalizeColor(dto.BackgroundColor);
        if (background is not null && !HexColor().IsMatch(background))
        {
            return (null, "Background colour must be a hex value such as #f5f5f5.");
        }

        var segments = new List<BannerSegment>();
        foreach (var s in dto.Segments ?? new List<BannerSegmentDto>())
        {
            // NOT trimmed, deliberately. Each segment is its own field, so the space BETWEEN two
            // of them has to be typed at the end of one or the start of the next. Trimming deleted
            // exactly those characters and ran every segment together with no way to separate them.
            //
            // An EMPTY segment is still dropped, because that is the row nobody has filled in yet.
            // A whitespace one is kept, because that is a separator somebody typed on purpose.
            var text = s.Text ?? string.Empty;
            if (text.Length == 0)
            {
                continue;
            }
            if (text.Length > MaxSegmentLength)
            {
                return (null, $"A banner segment may be at most {MaxSegmentLength} characters.");
            }

            var color = NormalizeColor(s.Color);
            if (color is not null && !HexColor().IsMatch(color))
            {
                return (null, $"Segment colour must be a hex value such as #c62828, not {color}.");
            }

            var href = string.IsNullOrWhiteSpace(s.Href) ? null : s.Href.Trim();
            if (href is not null && !IsSafeHref(href))
            {
                return (null, "A link must start with http://, https://, or / for a page in this app.");
            }

            segments.Add(new BannerSegment { Text = text, Color = color, Href = href, Bold = s.Bold });
        }

        // At least one segment has to carry something other than spaces, or the banner is a
        // coloured strip with nothing in it that nobody could explain.
        if (!segments.Any(x => x.Text.Trim().Length > 0))
        {
            return (null, "A banner needs at least one segment of text.");
        }
        if (segments.Count > MaxSegments)
        {
            return (null, $"A banner may have at most {MaxSegments} segments.");
        }

        return (segments, null);
    }

    private static bool IsSafeHref(string href) =>
        href.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || (href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal));
}
