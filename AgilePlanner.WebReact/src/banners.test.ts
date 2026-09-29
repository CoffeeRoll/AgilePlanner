import { describe, expect, it } from "vitest";
import { externalLinkProps, hasContent, isInternalHref, segmentColor } from "./banners";
import type { BannerSegmentDto } from "./types";

/**
 * Banner rendering decisions (AP-24).
 *
 * The server decides what a banner may contain and refuses the rest; this covers the half that
 * happens afterwards, in the browser, where the same value can still be rendered two different
 * ways. Both directions are wrong in ways nobody reports as a bug: an internal path opened as an
 * external link reloads the app and loses unsaved work, and an external URL routed internally
 * lands on a route that does not exist.
 */

const segment = (over: Partial<BannerSegmentDto> = {}): BannerSegmentDto => ({
  text: "Maintenance on Saturday",
  ...over,
});

describe("isInternalHref", () => {
  it("routes app paths internally", () => {
    expect(isInternalHref("/projects")).toBe(true);
    expect(isInternalHref("/projects/1/board")).toBe(true);
  });

  it("does not route absolute URLs internally", () => {
    expect(isInternalHref("https://example.com")).toBe(false);
    expect(isInternalHref("http://example.com")).toBe(false);
  });

  it("does not treat a protocol-relative URL as an app path", () => {
    // The whole trap in one case: it begins with a slash, so a naive check calls it internal,
    // and it points at somebody else's origin. The server refuses to store one; this agrees, so
    // the rule holds whichever layer happens to run.
    expect(isInternalHref("//evil.example.com/path")).toBe(false);
  });
});

describe("externalLinkProps", () => {
  it("severs the opener on external links", () => {
    // Without noopener the opened page can navigate this one through window.opener. Administrators
    // author these, but that is not a reason to hand out a window handle.
    const props = externalLinkProps();
    expect(props.rel).toContain("noopener");
    expect(props.rel).toContain("noreferrer");
    expect(props.target).toBe("_blank");
  });
});

describe("segmentColor", () => {
  it("prefers the segment's own colour", () => {
    expect(segmentColor(segment({ color: "#c62828" }), "#000")).toBe("#c62828");
  });

  it("falls back when no colour was chosen", () => {
    expect(segmentColor(segment(), "#111")).toBe("#111");
    expect(segmentColor(segment({ color: null }), "#111")).toBe("#111");
  });

  it("treats an empty or blank colour as absent", () => {
    // The editor writes null when a field is cleared, but a banner posted by hand can carry "",
    // and an empty colour reaches CSS as a declaration with no value.
    expect(segmentColor(segment({ color: "" }), "#111")).toBe("#111");
    expect(segmentColor(segment({ color: "   " }), "#111")).toBe("#111");
  });
});

describe("hasContent", () => {
  it("ignores segments that are only whitespace", () => {
    // Matches what the server drops on save, so the editor's preview shows what will be stored
    // rather than the gap left by a row being typed into.
    expect(hasContent(segment({ text: "" }))).toBe(false);
    expect(hasContent(segment({ text: "   " }))).toBe(false);
    expect(hasContent(segment({ text: "Real" }))).toBe(true);
  });
});
