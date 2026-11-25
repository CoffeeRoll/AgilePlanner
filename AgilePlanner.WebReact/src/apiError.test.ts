import { describe, expect, it } from "vitest";
import { apiErrorMessage, apiMessageText } from "./apiError";
import { i18n } from "./i18n";

describe("apiErrorMessage", () => {
  it("reads ProblemDetails.detail - the thing that says what happened to THIS request", () => {
    // The shape a plugin refusal arrives in. Discarding it turns a precise 403 into
    // "Something went wrong."
    const rejection = {
      status: 403,
      data: {
        title: "The plugin is not permitted to do that",
        detail:
          "Plugin 'Planning poker' was denied 'workitems:read' on project 1: the capability has not been granted",
      },
    };

    expect(apiErrorMessage(rejection)).toContain("Planning poker");
    expect(apiErrorMessage(rejection)).toContain("has not been granted");
  });

  it("falls back to the title when there is no detail", () => {
    expect(apiErrorMessage({ status: 403, data: { title: "Forbidden" } })).toBe("Forbidden");
  });

  it("shows a plain string body as-is", () => {
    // A few endpoints still answer with a bare string: a 409 from the test runner, for one.
    expect(apiErrorMessage({ status: 400, data: "A board needs at least two columns." })).toBe(
      "A board needs at least two columns.",
    );
  });

  it("still handles a real Error", () => {
    expect(apiErrorMessage(new Error("Failed to fetch"))).toBe("Failed to fetch");
  });

  it("falls back when there is genuinely nothing to say", () => {
    expect(apiErrorMessage({ status: 500, data: {} })).toBe("Something went wrong.");
    expect(apiErrorMessage(undefined, "Couldn't start the room.")).toBe("Couldn't start the room.");
  });

  it("ignores empty strings rather than showing a blank message", () => {
    expect(apiErrorMessage({ data: "   " })).toBe("Something went wrong.");
    expect(apiErrorMessage({ data: { detail: "", title: "Forbidden" } })).toBe("Forbidden");
  });

  describe("a coded error", () => {
    // The server's English differs from the catalog's here on purpose, to show which was used.
    const coded = (code: string, args: Record<string, unknown> = {}) => ({
      status: 400,
      data: { code, args, detail: "The server's English.", title: "Bad Request" },
    });

    it("is written from the catalog when it knows the code", () => {
      expect(apiErrorMessage(coded("banners.segmentColor", { color: "red" }))).toBe(
        "Segment color must be a hex value such as #c62828, not red.",
      );
    });

    it("shows the server's English for a code the catalog does not know", () => {
      // A server newer than this client, or a plugin's own code.
      expect(apiErrorMessage(coded("plugins.triage.queueFull"))).toBe("The server's English.");
    });

    it("chooses a plural form from the count it is sent", () => {
      expect(apiErrorMessage(coded("banners.tooManySegments", { count: 1 }))).toBe(
        "A banner may have at most 1 segment.",
      );
      expect(apiErrorMessage(coded("banners.tooManySegments", { count: 50 }))).toBe(
        "A banner may have at most 50 segments.",
      );
    });

    it("writes a calendar day the way the app does, and a range's missing end as open", () => {
      expect(
        apiErrorMessage(coded("cards.outsideParentDates", { parent: "Q1 launch", start: "2026-01-01", due: null })),
      ).toBe("Dates must fall within the dates of its parent, Q1 launch: Jan 1, 2026 to open.");
    });

    /** A plugin's code names its namespace, the plugin's package id, before a colon. */
    it("reads a plugin's code from that plugin's catalog, and its English when that has none", () => {
      i18n.addResourceBundle("en-US", "Test.Plugins.Triage", { errors: { queueFull: "The triage queue is full." } });

      expect(apiErrorMessage(coded("Test.Plugins.Triage:queueFull"))).toBe("The triage queue is full.");
      expect(apiErrorMessage(coded("Test.Plugins.Triage:somethingNew"))).toBe("The server's English.");
      expect(apiErrorMessage(coded("Test.Plugins.Unknown:queueFull"))).toBe("The server's English.");
    });

    it("reads an argument only as a value, never as an i18next option", () => {
      // As an option, `ns` would send the lookup to a namespace that does not exist.
      expect(apiErrorMessage(coded("banners.noText", { ns: "plugin" }))).toBe(
        "A banner needs at least one segment of text.",
      );
    });
  });
});

describe("apiMessageText", () => {
  // A sentence in a successful response: why a partner app has nowhere to go, for one.
  const message = (code: string, args: Record<string, unknown> = {}) => ({
    code,
    args,
    detail: "The server's English.",
  });

  it("writes the sentence from the catalog when it knows the code", () => {
    expect(apiMessageText(message("partnerApps.providerNotConfigured", { provider: "Jenkins" }))).toBe(
      "This deployment does not configure a public address for Jenkins.",
    );
  });

  it("shows the server's English for a code the catalog does not know", () => {
    expect(apiMessageText(message("plugins.triage.queueFull"))).toBe("The server's English.");
  });
});
