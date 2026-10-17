import { describe, expect, it } from "vitest";
import { apiErrorMessage } from "./apiError";

describe("apiErrorMessage", () => {
  it("reads ProblemDetails.detail - the thing that says what happened to THIS request", () => {
    // The shape a plugin refusal arrives in. Discarding it is what turned a precise 403 into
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
});
