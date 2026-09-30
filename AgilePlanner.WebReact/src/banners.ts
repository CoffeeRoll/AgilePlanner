/**
 * Banner display decisions, kept out of the component so they can be tested (AP-24).
 *
 * The server decides what a banner MAY contain; this decides how a permitted value is rendered.
 * The two are different jobs and only one of them needs a browser.
 */
import type { BannerDto, BannerSegmentDto } from "./types";

/**
 * Which banners this reader has hidden: banner id to the `updatedAt` of the version they hid.
 *
 * THE VERSION IS THE WHOLE MECHANISM. Storing a bare "dismissed" flag would need something to go
 * back and clear it whenever a banner changed; storing WHICH VERSION was dismissed means an
 * edited banner simply stops matching and reappears, with nothing to maintain and nothing to
 * forget. Reordering does not touch `updatedAt`, so dragging the strip around leaves dismissals
 * standing, which is the boundary we want.
 *
 * Per browser rather than per account, deliberately. A dismissal is a reading convenience of the
 * same kind as a collapsed sidebar, and losing one because somebody cleared their site data is
 * the safe direction to fail for a notice an administrator wanted seen.
 */
export type BannerDismissals = Record<string, string>;

/** Whether this reader has hidden this exact version of this banner. */
export function isDismissed(banner: BannerDto, dismissed: BannerDismissals): boolean {
  return dismissed[String(banner.id)] === banner.updatedAt;
}

/** The dismissals after hiding one banner. */
export function dismissBanner(dismissed: BannerDismissals, banner: BannerDto): BannerDismissals {
  return { ...dismissed, [String(banner.id)]: banner.updatedAt };
}

/**
 * The banners to actually show.
 *
 * A banner that is NOT dismissible is shown whatever the stored dismissals say. The check is not
 * redundant: stored state is a file on the reader's machine, and the one banner that must never
 * be hideable should not depend on it being well formed.
 */
export function visibleBanners(banners: BannerDto[], dismissed: BannerDismissals): BannerDto[] {
  return banners.filter((b) => !b.isDismissible || !isDismissed(b, dismissed));
}

/**
 * Drops entries for banners that no longer exist, so the stored map cannot grow without limit as
 * banners come and go.
 */
export function pruneDismissals(
  dismissed: BannerDismissals,
  banners: BannerDto[],
): BannerDismissals {
  const live = new Set(banners.map((b) => String(b.id)));
  return Object.fromEntries(Object.entries(dismissed).filter(([id]) => live.has(id)));
}

/**
 * The same shape the server enforces: #rgb or #rrggbb, nothing else.
 *
 * Restated here rather than imported because the two run at different moments. The server checks
 * a banner being SAVED; this checks a value being TYPED, which passes through "#", "#c", "#c6"
 * on its way to "#c62828" and must survive every one of them.
 */
const HEX = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;

export function isHexColor(value: string | null | undefined): boolean {
  return typeof value === "string" && HEX.test(value.trim());
}

/**
 * The background to paint, given whatever is currently in the colour field.
 *
 * THIS GUARD IS NOT COSMETIC. MUI's getContrastText throws on a colour it cannot parse, and
 * "#" alone is one of those - so binding a colour field straight to it meant typing the first
 * character of any colour threw during render and blanked the entire page. An unparseable value
 * has to resolve to something paintable rather than reach MUI at all.
 */
export function bannerBackground(value: string | null | undefined, fallback: string): string {
  return isHexColor(value) ? (value as string).trim() : fallback;
}

/**
 * The project the reader is currently looking at, from the URL, or null on a page that is not
 * inside a project.
 *
 * Read from the path rather than from route params because the banner strip lives in AppLayout,
 * which wraps <Routes> rather than sitting inside one, so useParams sees nothing there.
 *
 * A project banner is shown only while its project is in view, so getting this wrong is not
 * cosmetic in either direction: returning null on a project page hides notices that should show,
 * and returning a stale id on the dashboard shows notices that should not.
 */
export function activeProjectId(pathname: string): number | null {
  const match = /^\/projects\/(\d+)(?:\/|$)/.exec(pathname);
  if (!match) {
    return null;
  }
  const id = Number(match[1]);
  return Number.isSafeInteger(id) && id > 0 ? id : null;
}

/**
 * Whether a link stays inside the app.
 *
 * Internal links go through the router, so following one does not reload the whole SPA. Getting
 * this wrong is not cosmetic in either direction: an external URL routed internally navigates to
 * a route that does not exist, and an internal path opened as an external link reloads the app
 * and loses everything unsaved.
 *
 * A protocol-relative URL ("//example.com") starts with a slash and is NOT internal. The server
 * refuses to store one, and this agrees with it so the rule does not depend on which layer ran.
 */
export function isInternalHref(href: string): boolean {
  return href.startsWith("/") && !href.startsWith("//");
}

/**
 * The attributes an external banner link must carry.
 *
 * `noopener` is the one that matters: without it the opened page gets a handle on this window
 * through `window.opener` and can navigate it elsewhere. Banner links are authored by
 * administrators, but "authored by someone trusted" is not the same as "safe to hand a window
 * handle to", and the cost of being right here is one attribute.
 */
export function externalLinkProps(): { target: string; rel: string } {
  return { target: "_blank", rel: "noopener noreferrer" };
}

/**
 * The colour a segment renders in: its own, or the strip's derived foreground.
 *
 * Anything that is not a hex colour falls back rather than reaching CSS, which keeps the
 * half-typed values the editor produces from rendering as an empty declaration, and agrees with
 * the server about what a colour is.
 */
export function segmentColor(segment: BannerSegmentDto, fallback: string): string {
  return isHexColor(segment.color) ? (segment.color as string).trim() : fallback;
}

/**
 * The order after dragging one banner onto another: the dragged one takes the target's place.
 *
 * Extracted because the arithmetic is asymmetric and quietly wrong in one direction if you get
 * it slightly off. Removing the dragged item first shifts every later index down by one, so
 * "insert at the target's index" means something different dragging DOWN than dragging UP, and
 * the off-by-one only shows in one of them. Doing the removal before reading the destination
 * makes both directions the same operation.
 *
 * Returns the list unchanged when the drag was a no-op or referred to an id that is not there,
 * so a stale drag cannot reorder anything.
 */
export function moveBanner(ids: number[], draggedId: number, targetId: number): number[] {
  const from = ids.indexOf(draggedId);
  const to = ids.indexOf(targetId);
  if (from < 0 || to < 0 || from === to) {
    return ids;
  }
  const next = [...ids];
  next.splice(from, 1);
  next.splice(to, 0, draggedId);
  return next;
}

/**
 * Whether a segment contributes anything to render.
 *
 * EMPTY is dropped; WHITESPACE is kept. The distinction is the only way an author can space
 * segments apart, because each one is its own field and the gap between two of them has to be
 * typed somewhere. A row nobody has touched yet is empty and disappears from the preview; a row
 * holding a deliberate space is a separator and survives. The server applies the same rule.
 */
export function hasContent(segment: BannerSegmentDto): boolean {
  return segment.text.length > 0;
}
