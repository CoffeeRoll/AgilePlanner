/**
 * Banner display decisions, kept out of the component so they can be tested (AP-24).
 *
 * The server decides what a banner MAY contain; this decides how a permitted value is rendered.
 * The two are different jobs and only one of them needs a browser.
 */
import type { BannerSegmentDto } from "./types";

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
 * An empty string is treated as absent. The editor writes null when a field is cleared, but a
 * banner saved before that, or one posted by hand, can carry "".
 */
export function segmentColor(segment: BannerSegmentDto, fallback: string): string {
  return segment.color && segment.color.trim() ? segment.color : fallback;
}

/**
 * Whether a segment contributes anything to render.
 *
 * Used for the editor's live preview, which would otherwise show the gap left by a row somebody
 * is still typing into. The server applies the same rule when saving, dropping blank segments
 * rather than refusing the banner.
 */
export function hasContent(segment: BannerSegmentDto): boolean {
  return segment.text.trim().length > 0;
}
